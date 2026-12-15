using System.Collections.Generic;
using System.Linq;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Runtime.InteropServices;
using Android.OS;

namespace SkiaSharp.Views.Android;

/// <summary>
/// One Vulkan device with its graphics queue and the Skia context drawing on it. The instance and the physical device
/// are shared by the process; every canvas gets its own device and context, because each renders on its own thread and
/// a Vulkan queue may not be used from two threads at once.
/// </summary>
internal sealed unsafe class VulkanGpu : IDisposable
{
    private static readonly object Lock = new();
    private static bool _probed;
    private static bool _available;
    private static IntPtr _instance;
    private static IntPtr _physicalDevice;
    private static uint _queueFamily;
    private static uint _apiVersion;
    private static string _deviceName;

    private static readonly string[] InstanceExtensions = { "VK_KHR_surface", "VK_KHR_android_surface" };
    private static readonly string[] DeviceExtensions = { "VK_KHR_swapchain" };

    /// <summary>
    /// Importing Android hardware buffers (camera frames) as Vulkan images on this device, for libraries that hand
    /// frames to the canvas without a CPU copy. Enabled only when the device lists all of them.
    /// </summary>
    private static readonly string[] HardwareBufferExtensions =
    {
        "VK_KHR_sampler_ycbcr_conversion", "VK_KHR_external_memory", "VK_KHR_dedicated_allocation",
        "VK_EXT_queue_family_foreign", "VK_ANDROID_external_memory_android_hardware_buffer",
    };

    private static string[] _enabledDeviceExtensions;
    private static bool _hardwareBuffers;

    /// <summary>The devices are created with the Android hardware buffer import extensions.</summary>
    public static bool CanImportHardwareBuffers => _hardwareBuffers;

    // Skia asks for every Vulkan function by name: instance-level through the instance, the rest through the device.
    private static readonly GRVkGetProcedureAddressDelegate GetProc = (name, instance, device) =>
        device != IntPtr.Zero ? Vk.vkGetDeviceProcAddr(device, name) : Vk.vkGetInstanceProcAddr(instance, name);

    public IntPtr Instance => _instance;
    public IntPtr PhysicalDevice => _physicalDevice;

    /// <summary>
    /// The device was created with the samplerAnisotropy feature on (only where the GPU offers it), so samplers made on
    /// it may filter anisotropically. False where the GPU lacks it: the device is then created as without the feature.
    /// </summary>
    public bool SamplerAnisotropy { get; private set; }
    public uint QueueFamily => _queueFamily;
    public IntPtr Device { get; private set; }
    public IntPtr Queue { get; private set; }
    public GRContext Context { get; private set; }

    private GRVkBackendContext _backend;

    /// <summary>
    /// Whether this device can draw with Vulkan: Android 7+, a Vulkan 1.1 GPU with a graphics queue. Probed once.
    /// False after <see cref="Disable"/>, when a Vulkan canvas failed at run time.
    /// </summary>
    public static bool IsAvailable
    {
        get
        {
            lock (Lock)
            {
                if (!_probed)
                {
                    _probed = true;
                    try
                    {
                        _available = Probe();
                    }
                    catch (Exception e)
                    {
                        global::Android.Util.Log.Warn("SkiaSharp", $"[Vulkan] not available: {e.Message}");
                        _available = false;
                    }
                }

                return _available;
            }
        }
    }

    /// <summary>The GPU's name, for logs.</summary>
    public static string DeviceName => _deviceName;

    /// <summary>Vulkan failed on this device: every canvas created from now on uses OpenGL.</summary>
    public static void Disable(string why)
    {
        lock (Lock)
        {
            _probed = true;
            _available = false;
        }

        global::Android.Util.Log.Warn("SkiaSharp", $"[Vulkan] disabled, falling back to OpenGL: {why}");
    }

    private static bool Probe()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.N)
            return false;

        // where the system draws its own UI with OpenGL, or runs as an emulator, Vulkan is not used: the Android
        // emulator pins HWUI to OpenGL (ro.boot.debug.hwui.renderer=skiagl) because its Vulkan cannot render Skia
        // (image uploads crash in its mapped memory, HWUI itself draws black on it), and Flutter turns it off there too
        var renderer = Vk.SystemProperty("debug.hwui.renderer");
        if (renderer is "skiagl" or "opengl" || Vk.SystemProperty("ro.kernel.qemu") == "1" || Vk.SystemProperty("ro.boot.qemu") == "1")
        {
            global::Android.Util.Log.Warn("SkiaSharp", $"[Vulkan] not used: the system renders with {(string.IsNullOrEmpty(renderer) ? "an emulator" : renderer)} here");
            return false;
        }

        var appName = Marshal.StringToHGlobalAnsi("SkiaSharp");
        var extensions = AllocStrings(InstanceExtensions);
        try
        {
            var app = new Vk.ApplicationInfo
            {
                sType = Vk.STRUCTURE_TYPE_APPLICATION_INFO,
                pApplicationName = appName,
                pEngineName = appName,
                apiVersion = Vk.API_VERSION_1_1,
            };
            var info = new Vk.InstanceCreateInfo
            {
                sType = Vk.STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
                pApplicationInfo = &app,
                enabledExtensionCount = (uint)InstanceExtensions.Length,
                ppEnabledExtensionNames = extensions,
            };
            if (Vk.vkCreateInstance(&info, IntPtr.Zero, out var instance) != Vk.SUCCESS || instance == IntPtr.Zero)
                return false;

            uint count = 0;
            Vk.vkEnumeratePhysicalDevices(instance, ref count, null);
            if (count == 0)
            {
                Vk.vkDestroyInstance(instance, IntPtr.Zero);
                return false;
            }

            var devices = stackalloc IntPtr[(int)count];
            Vk.vkEnumeratePhysicalDevices(instance, ref count, devices);

            var properties = stackalloc byte[1024];
            for (var d = 0; d < count; d++)
            {
                // VkPhysicalDeviceProperties: apiVersion first, deviceName (256 chars) at offset 20
                Vk.vkGetPhysicalDeviceProperties(devices[d], properties);
                var apiVersion = *(uint*)properties;
                if (apiVersion < Vk.API_VERSION_1_1)
                    continue;

                uint families = 0;
                Vk.vkGetPhysicalDeviceQueueFamilyProperties(devices[d], ref families, null);
                var props = new Vk.QueueFamilyProperties[(int)families];
                fixed (Vk.QueueFamilyProperties* propsPtr = props)
                    Vk.vkGetPhysicalDeviceQueueFamilyProperties(devices[d], ref families, propsPtr);
                for (uint f = 0; f < families; f++)
                {
                    if ((props[f].queueFlags & Vk.QUEUE_GRAPHICS_BIT) == 0 || props[f].queueCount == 0)
                        continue;

                    _instance = instance;
                    _physicalDevice = devices[d];
                    _queueFamily = f;
                    _apiVersion = Vk.API_VERSION_1_1;
                    _deviceName = Marshal.PtrToStringUTF8((IntPtr)(properties + 20));
                    global::Android.Util.Log.Warn("SkiaSharp", $"[Vulkan] available: {_deviceName}, API {apiVersion >> 22}.{(apiVersion >> 12) & 0x3FF}");
                    return true;
                }
            }

            Vk.vkDestroyInstance(instance, IntPtr.Zero);
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(appName);
            FreeStrings(extensions, InstanceExtensions.Length);
        }
    }

    /// <summary>A device, its queue and a Skia context on it, or null when Vulkan does not work here.</summary>
    /// <summary>Devices of closed windows, kept for the next window (see <see cref="Park"/>).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentBag<VulkanGpu> Parked = new();

    /// <summary>
    /// The window is gone: its Skia context is abandoned with all its GPU memory released now, and the device is kept
    /// for the next window instead of destroyed. Skia objects made with the context can outlive the window (a control's
    /// GPU cache, an image a library imported, a page that is never collected) and are freed later, also by the
    /// Finalizer: through the abandoned context that makes no Vulkan call and frees nothing more on the GPU, while the
    /// device they were made on still exists (with it destroyed that freeing crashed in the driver). Call on the thread
    /// that drew with it, after the window's own Vulkan objects are destroyed and the device is idle.
    /// </summary>
    public void Park()
    {
        Context?.AbandonContext(true);
        Context?.Dispose();
        Context = null;
        Parked.Add(this);
    }

    // Devices a Skia context was made on that can no longer be used (Vulkan failed): never reused and never
    // destroyed, as Skia objects made on them can still be freed later, also by the finalizer, through the device.
    private static readonly System.Collections.Concurrent.ConcurrentBag<VulkanGpu> Quarantined = new();

    /// <summary>Lets go of this device after a failure: the context is abandoned with its resources, the device kept alive.</summary>
    public void Quarantine()
    {
        Context?.AbandonContext(true);
        Context?.Dispose();
        Context = null;
        Quarantined.Add(this);
    }

    public static VulkanGpu Create()
    {
        if (!IsAvailable)
            return null;

        // a kept device gets a new Skia context: the old one was abandoned with its window
        while (Parked.TryTake(out var parked))
        {
            parked.Context = GRContext.CreateVulkan(parked._backend);
            if (parked.Context != null)
                return parked;
            parked.Quarantine(); // its old context was exposed: keep the device alive
        }

        var gpu = new VulkanGpu();
        try
        {
            if (gpu.CreateDevice())
                return gpu;
        }
        catch (Exception e)
        {
            global::Android.Util.Log.Warn("SkiaSharp", $"[Vulkan] device: {e.Message}");
        }

        gpu.Dispose();
        return null;
    }

    private bool CreateDevice()
    {
        var priority = 1f;
        var queueInfo = new Vk.DeviceQueueCreateInfo
        {
            sType = Vk.STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
            queueFamilyIndex = _queueFamily,
            queueCount = 1,
            pQueuePriorities = &priority,
        };
        if (_enabledDeviceExtensions == null)
        {
            _hardwareBuffers = HasDeviceExtensions(HardwareBufferExtensions);
            _enabledDeviceExtensions = _hardwareBuffers
                ? DeviceExtensions.Concat(HardwareBufferExtensions).ToArray()
                : DeviceExtensions;
            if (_hardwareBuffers)
                global::Android.Util.Log.Warn("SkiaSharp", "[Vulkan] Android hardware buffer import enabled");
        }

        // samplerAnisotropy on only where the GPU reports it; without it the device is created exactly as before
        var features = stackalloc uint[Vk.PhysicalDeviceFeaturesCount];
        Vk.vkGetPhysicalDeviceFeatures(_physicalDevice, features);
        var anisotropy = features[Vk.FeatureSamplerAnisotropy] != 0;

        var device = CreateDevice(&queueInfo, _enabledDeviceExtensions, anisotropy);
        if (device == IntPtr.Zero && anisotropy)
        {
            // never lose the canvas over an optional feature
            global::Android.Util.Log.Warn("SkiaSharp", "[Vulkan] device with sampler anisotropy failed, created without it");
            anisotropy = false;
            device = CreateDevice(&queueInfo, _enabledDeviceExtensions, false);
        }
        if (device == IntPtr.Zero && _hardwareBuffers)
        {
            // never lose the canvas over the extra extensions: the device as before
            global::Android.Util.Log.Warn("SkiaSharp", "[Vulkan] device with hardware buffer import failed, created without it");
            _hardwareBuffers = false;
            _enabledDeviceExtensions = DeviceExtensions;
            device = CreateDevice(&queueInfo, _enabledDeviceExtensions, anisotropy);
        }
        if (device == IntPtr.Zero)
            return false;

        SamplerAnisotropy = anisotropy;

        Device = device;
        Vk.vkGetDeviceQueue(device, _queueFamily, 0, out var queue);
        Queue = queue;

        _backend = new GRVkBackendContext
        {
            VkInstance = _instance,
            VkPhysicalDevice = _physicalDevice,
            VkDevice = Device,
            VkQueue = Queue,
            GraphicsQueueIndex = _queueFamily,
            MaxAPIVersion = _apiVersion,
            GetProcedureAddress = GetProc,
            Extensions = GRVkExtensions.Create(GetProc, _instance, _physicalDevice, InstanceExtensions, _enabledDeviceExtensions),
        };

        Context = GRContext.CreateVulkan(_backend);
        return Context != null;
    }

    private static IntPtr CreateDevice(Vk.DeviceQueueCreateInfo* queueInfo, string[] deviceExtensions, bool samplerAnisotropy)
    {
        var extensions = AllocStrings(deviceExtensions);
        try
        {
            var features = stackalloc uint[Vk.PhysicalDeviceFeaturesCount];
            features[Vk.FeatureSamplerAnisotropy] = 1;
            var info = new Vk.DeviceCreateInfo
            {
                sType = Vk.STRUCTURE_TYPE_DEVICE_CREATE_INFO,
                queueCreateInfoCount = 1,
                pQueueCreateInfos = queueInfo,
                enabledExtensionCount = (uint)deviceExtensions.Length,
                ppEnabledExtensionNames = extensions,
                pEnabledFeatures = samplerAnisotropy ? (IntPtr)features : IntPtr.Zero,
            };
            return Vk.vkCreateDevice(_physicalDevice, &info, IntPtr.Zero, out var device) == Vk.SUCCESS ? device : IntPtr.Zero;
        }
        finally
        {
            FreeStrings(extensions, deviceExtensions.Length);
        }
    }

    /// <summary>The physical device lists every one of these extensions.</summary>
    private static bool HasDeviceExtensions(string[] wanted)
    {
        uint count = 0;
        if (Vk.vkEnumerateDeviceExtensionProperties(_physicalDevice, IntPtr.Zero, ref count, null) != Vk.SUCCESS || count == 0)
            return false;

        var buffer = new byte[count * Vk.ExtensionPropertiesSize];
        fixed (byte* properties = buffer)
        {
            if (Vk.vkEnumerateDeviceExtensionProperties(_physicalDevice, IntPtr.Zero, ref count, properties) != Vk.SUCCESS)
                return false;

            var listed = new HashSet<string>();
            for (var i = 0; i < count; i++)
                listed.Add(Marshal.PtrToStringAnsi((IntPtr)(properties + i * Vk.ExtensionPropertiesSize)));
            return wanted.All(listed.Contains);
        }
    }

    public void Dispose()
    {
        if (Device != IntPtr.Zero)
            Vk.vkDeviceWaitIdle(Device);

        Context?.AbandonContext(true);
        Context?.Dispose();
        Context = null;

        _backend?.Extensions?.Dispose();
        _backend?.Dispose();
        _backend = null;

        if (Device != IntPtr.Zero)
        {
            Vk.vkDestroyDevice(Device, IntPtr.Zero);
            Device = IntPtr.Zero;
        }
    }

    private static IntPtr AllocStrings(string[] values)
    {
        var array = Marshal.AllocHGlobal(IntPtr.Size * values.Length);
        for (var i = 0; i < values.Length; i++)
            Marshal.WriteIntPtr(array, i * IntPtr.Size, Marshal.StringToHGlobalAnsi(values[i]));
        return array;
    }

    private static void FreeStrings(IntPtr array, int count)
    {
        for (var i = 0; i < count; i++)
            Marshal.FreeHGlobal(Marshal.ReadIntPtr(array, i * IntPtr.Size));
        Marshal.FreeHGlobal(array);
    }

}
