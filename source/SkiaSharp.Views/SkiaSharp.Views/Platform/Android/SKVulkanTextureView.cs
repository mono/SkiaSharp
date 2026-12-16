using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using Android.Content;
using Android.Graphics;
using Android.Opengl;
using Android.Runtime;
using Android.Views;
using SKPaintGLSurfaceEventArgs = SkiaSharp.Views.Android.SKPaintGLSurfaceEventArgs;

namespace SkiaSharp.Views.Android;

/// <summary>
/// A TextureView drawn with Vulkan: its window gets a Vulkan swapchain, drawn on a thread of its own like
/// <see cref="SKGLTextureView"/> (same PaintSurface, RenderMode and RequestRender).
/// Each frame draws straight into the acquired swapchain image. SkiaSharp cannot hand Skia semaphores or a
/// present layout, so the view orders the work itself on the one queue: a barrier that waits for the acquire moves the
/// image to color-attachment layout before Skia's commands, and one after Skia's flush moves it to present layout and
/// signals the present. When Vulkan fails here, <see cref="VulkanFailed"/> asks for an OpenGL canvas instead.
/// </summary>
internal unsafe class SKVulkanTextureView : TextureView, TextureView.ISurfaceTextureListener, Choreographer.IFrameCallback
{
    private const int FramesInFlight = 2;
    private const ulong WaitNanos = 2_000_000_000; // a frame that cannot get an image or a fence in 2 s: the window is gone

    private readonly object _sync = new();
    private readonly float _density;
    private Thread _thread;

    // shared with the UI thread, under _sync
    private bool _exit;
    private bool _renderRequested;
    private bool _continuous;
    private IntPtr _window;
    private Surface _windowSurface;
    private bool _windowChanged;
    private int _width;
    private int _height;
    private bool _sizeChanged;
    private bool _releaseWindow;
    private bool _windowReleased;
    private IntPtr _pendingWindow;
    private Surface _pendingWindowSurface;

    // render thread only
    private VulkanGpu _gpu;
    private ulong _surface;
    private ulong _swapchain;
    private bool _recreateSwapchain;
    private ulong[] _images = Array.Empty<ulong>();
    private SKSurface[] _surfaces = Array.Empty<SKSurface>();
    private GRBackendRenderTarget[] _targets = Array.Empty<GRBackendRenderTarget>();
    private GRBackendTexture[] _textures = Array.Empty<GRBackendTexture>();
    private SKPaintGLSurfaceEventArgs[] _args = Array.Empty<SKPaintGLSurfaceEventArgs>();
    private ulong[] _renderDone = Array.Empty<ulong>();
    private readonly ulong[] _acquired = new ulong[FramesInFlight];
    private readonly ulong[] _fences = new ulong[FramesInFlight];
    private readonly IntPtr[] _before = new IntPtr[FramesInFlight];
    private readonly IntPtr[] _after = new IntPtr[FramesInFlight];
    private ulong _commandPool;
    private uint _format;
    private SKColorType _colorType;
    private int _swapWidth;
    private int _swapHeight;
    private int _frame;

    public SKVulkanTextureView(Context context) : base(context)
    {
        _density = Resources?.DisplayMetrics?.Density ?? 1;
        SurfaceTextureListener = this;
    }

    protected SKVulkanTextureView(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    /// <summary>Raised on the render thread with the surface to draw this frame on.</summary>
    public event EventHandler<SKPaintGLSurfaceEventArgs> PaintSurface;

    /// <summary>Raised on the UI thread when Vulkan failed on this device: the canvas should be recreated with OpenGL.</summary>
    public event EventHandler<string> VulkanFailed;

    /// <summary>The size of the surface drawn on, in pixels.</summary>
    public SKSize CanvasSize => new SKSize(_swapWidth, _swapHeight);

    /// <summary>The Skia context drawing on this view, null until the first frame.</summary>
    public GRContext GRContext => _gpu?.Context;

    /// <summary>
    /// The Vulkan handles <see cref="GRContext"/> draws with, for libraries that create their own images on the same
    /// device (camera frames imported from Android hardware buffers). Read on the canvas render thread; zero until the
    /// first frame. A new device (the surface or context recreated) gives new values: compare <see cref="VkDevice"/>.
    /// </summary>
    public IntPtr VkInstance => _gpu?.Instance ?? IntPtr.Zero;

    /// <inheritdoc cref="VkInstance"/>
    public IntPtr VkPhysicalDevice => _gpu?.PhysicalDevice ?? IntPtr.Zero;

    /// <inheritdoc cref="VkInstance"/>
    public IntPtr VkDevice => _gpu?.Device ?? IntPtr.Zero;

    /// <inheritdoc cref="VkInstance"/>
    public IntPtr VkQueue => _gpu?.Queue ?? IntPtr.Zero;

    /// <inheritdoc cref="VkInstance"/>
    public uint VkQueueFamily => _gpu?.QueueFamily ?? 0;

    /// <summary>The device has samplerAnisotropy on: samplers made on it may set anisotropyEnable (see VulkanGpu.SamplerAnisotropy).</summary>
    public bool VkSamplerAnisotropy => _gpu?.SamplerAnisotropy ?? false;

    /// <summary>
    /// The device was created with the Android hardware buffer import extensions
    /// (VK_ANDROID_external_memory_android_hardware_buffer and its dependencies): importing them is allowed.
    /// False while no device exists or when the GPU does not list them.
    /// </summary>
    public bool CanImportHardwareBuffers => _gpu != null && VulkanGpu.CanImportHardwareBuffers;

    /// <summary>Draws in device-independent units, the surface scaled by the screen density.</summary>
    public bool IgnorePixelScaling { get; set; }


    public Rendermode RenderMode
    {
        get => _continuous ? Rendermode.Continuously : Rendermode.WhenDirty;
        set
        {
            lock (_sync)
                _continuous = value == Rendermode.Continuously;
            if (_continuous)
                PaceContinuousFrames();
            else
                StopPacing();
        }
    }

    // Continuously draws one frame per display refresh, as the OpenGL view does: the TextureView's queue does not
    // block the producer at the refresh rate, so the frames are asked for on each vsync of the UI thread.
    private bool _vsyncPosted;

    private void PaceContinuousFrames()
    {
        if (_continuous && !_vsyncPosted && IsAttachedToWindow)
        {
            _vsyncPosted = true;
            Choreographer.Instance?.PostFrameCallback(this);
        }
    }

    private void StopPacing()
    {
        if (!_vsyncPosted)
            return;
        _vsyncPosted = false;
        Choreographer.Instance?.RemoveFrameCallback(this);
    }

    public void DoFrame(long frameTimeNanos)
    {
        _vsyncPosted = false;
        if (!_continuous || !IsAttachedToWindow)
            return;
        RequestRender();
        PaceContinuousFrames();
    }

    protected override void OnDetachedFromWindow()
    {
        StopPacing();
        base.OnDetachedFromWindow();
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        PaceContinuousFrames();
    }

    public void RequestRender()
    {
        lock (_sync)
        {
            _renderRequested = true;
            Monitor.PulseAll(_sync);
        }
    }

    #region SURFACE (UI thread)

    public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height)
    {
        var windowSurface = new Surface(surface);
        var window = Vk.ANativeWindow_fromSurface(JNIEnv.Handle, windowSurface.Handle);
        lock (_sync)
        {
            _windowSurface = windowSurface;
            _window = window;
            _windowChanged = true;
            _width = width;
            _height = height;
            _sizeChanged = true;
            _renderRequested = true;
            if (_thread == null)
            {
                _thread = new Thread(Run) { Name = "SkiaSharp Vulkan", IsBackground = true };
                _thread.Start();
            }

            Monitor.PulseAll(_sync);
        }
    }

    public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height)
    {
        lock (_sync)
        {
            _width = width;
            _height = height;
            _sizeChanged = true;
            _renderRequested = true;
            Monitor.PulseAll(_sync);
        }
    }

    public bool OnSurfaceTextureDestroyed(SurfaceTexture surface)
    {
        ReleaseWindow();
        return true;
    }

    public void OnSurfaceTextureUpdated(SurfaceTexture surface)
    {
    }

    /// <summary>The render thread lets go of the window (swapchain and Vulkan surface), then the window is released.</summary>
    private void ReleaseWindow()
    {
        IntPtr window;
        Surface windowSurface;
        lock (_sync)
        {
            if (_thread is { IsAlive: true } && _window != IntPtr.Zero)
            {
                _releaseWindow = true;
                _windowReleased = false;
                Monitor.PulseAll(_sync);
                var until = DateTime.UtcNow.AddSeconds(2);
                while (!_windowReleased && _thread.IsAlive && DateTime.UtcNow < until)
                    Monitor.Wait(_sync, 100);
            }

            window = _window;
            windowSurface = _windowSurface;
            _window = IntPtr.Zero;
            _windowSurface = null;

            // the render thread did not let go of the window in time: it may still use it, so it is not released here
            // (one window reference is kept rather than freed under a Vulkan surface)
            if (_thread is { IsAlive: true } && !_windowReleased && window != IntPtr.Zero)
            {
                // the render thread releases it once it has let go of it
                _pendingWindow = window;
                _pendingWindowSurface = windowSurface;
                window = IntPtr.Zero;
                windowSurface = null;
            }
        }

        if (window != IntPtr.Zero)
            Vk.ANativeWindow_release(window);
        windowSurface?.Release();
        windowSurface?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseWindow();
            Thread thread;
            lock (_sync)
            {
                _exit = true;
                thread = _thread;
                Monitor.PulseAll(_sync);
            }

            thread?.Join(2000);
        }

        base.Dispose(disposing);
    }

    #endregion

    #region RENDER THREAD

    // An exception from the app's PaintSurface handler: rethrown on the render thread once the frame is finished and
    // the view's Vulkan objects are released, outside the backend failure handling (it is the app's error, not a
    // Vulkan failure, so Vulkan is not turned off). Unhandled on that thread, it surfaces the same way as an
    // exception thrown on the OpenGL render thread.
    private ExceptionDispatchInfo _paintError;

    private void Run()
    {
        RunLoop();
        _paintError?.Throw(); // original stack kept
    }

    private void RunLoop()
    {
        try
        {
            while (true)
            {
                IntPtr window;
                int width, height;
                bool windowChanged, sizeChanged, release, render;
                lock (_sync)
                {
                    while (!_exit && !_releaseWindow && !_windowChanged
                           && !(_window != IntPtr.Zero && _width > 0 && _height > 0 && (_renderRequested || _recreateSwapchain)))
                        Monitor.Wait(_sync);

                    if (_exit)
                        break;

                    release = _releaseWindow;
                    windowChanged = _windowChanged;
                    _windowChanged = false;
                    window = _window;
                    width = _width;
                    height = _height;
                    sizeChanged = _sizeChanged;
                    _sizeChanged = false;
                    render = _renderRequested || _continuous;
                    _renderRequested = false;
                }

                if (release)
                {
                    DestroySurface();
                    ReleasePendingWindow();
                    lock (_sync)
                    {
                        _releaseWindow = false;
                        _windowReleased = true;
                        Monitor.PulseAll(_sync);
                    }

                    continue;
                }

                if (windowChanged)
                    DestroySurface();

                if (window == IntPtr.Zero || width <= 0 || height <= 0)
                    continue;

                if (_gpu == null)
                {
                    _gpu = VulkanGpu.Create();
                    if (_gpu == null || !CreateFrameSync())
                    {
                        Fail("no Vulkan device or Skia context");
                        return;
                    }
                }

                if (_surface == 0)
                {
                    if (!CreateSurface(window))
                    {
                        Fail("cannot create a Vulkan surface for the window");
                        return;
                    }

                    sizeChanged = true;
                }

                if (sizeChanged || _recreateSwapchain || _swapchain == 0)
                {
                    _recreateSwapchain = false;
                    if (!CreateSwapchain(width, height))
                    {
                        Fail("cannot create a swapchain");
                        return;
                    }

                    render = true;
                }

                if (render && !RenderFrame())
                    return;

                if (_paintError != null)
                    return; // the frame went out; stop the loop and rethrow after cleanup
            }
        }
        catch (Exception e)
        {
            global::Android.Util.Log.Warn("SkiaSharp", e.ToString());
            Fail(e.Message);
        }
        finally
        {
            DestroyAll();
            ReleasePendingWindow();
            lock (_sync)
            {
                _windowReleased = true;
                Monitor.PulseAll(_sync);
            }
        }
    }

    private void ReleasePendingWindow()
    {
        IntPtr window;
        Surface windowSurface;
        lock (_sync)
        {
            window = _pendingWindow;
            windowSurface = _pendingWindowSurface;
            _pendingWindow = IntPtr.Zero;
            _pendingWindowSurface = null;
        }

        if (window != IntPtr.Zero)
            Vk.ANativeWindow_release(window);
        windowSurface?.Release();
        windowSurface?.Dispose();
    }

    private void Fail(string why)
    {
        VulkanGpu.Disable(why);
        PostToMain(() => VulkanFailed?.Invoke(this, why));
    }

    private bool CreateFrameSync()
    {
        var device = _gpu.Device;
        var semaphoreInfo = new Vk.SemaphoreCreateInfo { sType = Vk.STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        var fenceInfo = new Vk.FenceCreateInfo { sType = Vk.STRUCTURE_TYPE_FENCE_CREATE_INFO, flags = Vk.FENCE_CREATE_SIGNALED_BIT };
        var poolInfo = new Vk.CommandPoolCreateInfo
        {
            sType = Vk.STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
            flags = Vk.COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
            queueFamilyIndex = _gpu.QueueFamily,
        };
        if (Vk.vkCreateCommandPool(device, &poolInfo, IntPtr.Zero, out _commandPool) != Vk.SUCCESS)
            return false;

        var allocate = new Vk.CommandBufferAllocateInfo
        {
            sType = Vk.STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
            commandPool = _commandPool,
            commandBufferCount = 1,
        };
        for (var i = 0; i < FramesInFlight; i++)
        {
            if (Vk.vkCreateSemaphore(device, &semaphoreInfo, IntPtr.Zero, out _acquired[i]) != Vk.SUCCESS
                || Vk.vkCreateFence(device, &fenceInfo, IntPtr.Zero, out _fences[i]) != Vk.SUCCESS)
                return false;

            IntPtr before, after;
            if (Vk.vkAllocateCommandBuffers(device, &allocate, &before) != Vk.SUCCESS
                || Vk.vkAllocateCommandBuffers(device, &allocate, &after) != Vk.SUCCESS)
                return false;
            _before[i] = before;
            _after[i] = after;
        }

        return true;
    }

    private bool CreateSurface(IntPtr window)
    {
        var info = new Vk.AndroidSurfaceCreateInfoKHR
        {
            sType = Vk.STRUCTURE_TYPE_ANDROID_SURFACE_CREATE_INFO_KHR,
            window = window,
        };
        if (Vk.vkCreateAndroidSurfaceKHR(_gpu.Instance, &info, IntPtr.Zero, out _surface) != Vk.SUCCESS)
        {
            _surface = 0;
            return false;
        }

        Vk.vkGetPhysicalDeviceSurfaceSupportKHR(_gpu.PhysicalDevice, _gpu.QueueFamily, _surface, out var supported);
        return supported != 0;
    }

    private bool CreateSwapchain(int width, int height)
    {
        var device = _gpu.Device;
        Vk.vkDeviceWaitIdle(device);
        DestroySwapchainImages();

        if (Vk.vkGetPhysicalDeviceSurfaceCapabilitiesKHR(_gpu.PhysicalDevice, _surface, out var caps) != Vk.SUCCESS)
            return false;

        // the view's size, not the surface's current extent: right after a resize the window still reports the old
        // buffer size, and a swapchain of that size would be stretched over the new view. Android sizes the buffers to
        // the swapchain, any extent between the min and the max.
        width = (int)Math.Clamp((uint)width, Math.Max(1, caps.minWidth), Math.Max(1, caps.maxWidth));
        height = (int)Math.Clamp((uint)height, Math.Max(1, caps.minHeight), Math.Max(1, caps.maxHeight));

        // the format Skia draws: RGBA where the window offers it (Android always does), else BGRA
        uint formatCount = 0;
        Vk.vkGetPhysicalDeviceSurfaceFormatsKHR(_gpu.PhysicalDevice, _surface, ref formatCount, null);
        var formats = stackalloc Vk.SurfaceFormatKHR[(int)Math.Max(1, formatCount)];
        Vk.vkGetPhysicalDeviceSurfaceFormatsKHR(_gpu.PhysicalDevice, _surface, ref formatCount, formats);
        _format = 0;
        for (var i = 0; i < formatCount && _format == 0; i++)
            if (formats[i].format == Vk.FORMAT_R8G8B8A8_UNORM)
                _format = Vk.FORMAT_R8G8B8A8_UNORM;
        for (var i = 0; i < formatCount && _format == 0; i++)
            if (formats[i].format == Vk.FORMAT_B8G8R8A8_UNORM)
                _format = Vk.FORMAT_B8G8R8A8_UNORM;
        if (_format == 0)
            return false;
        _colorType = _format == Vk.FORMAT_R8G8B8A8_UNORM ? SKColorType.Rgba8888 : SKColorType.Bgra8888;

        // a TextureView composites with alpha: let the window's own blending apply, as the OpenGL canvas does
        var alpha = (caps.supportedCompositeAlpha & Vk.COMPOSITE_ALPHA_INHERIT_BIT_KHR) != 0 ? Vk.COMPOSITE_ALPHA_INHERIT_BIT_KHR
            : (caps.supportedCompositeAlpha & Vk.COMPOSITE_ALPHA_PRE_MULTIPLIED_BIT_KHR) != 0 ? Vk.COMPOSITE_ALPHA_PRE_MULTIPLIED_BIT_KHR
            : (caps.supportedCompositeAlpha & Vk.COMPOSITE_ALPHA_POST_MULTIPLIED_BIT_KHR) != 0 ? Vk.COMPOSITE_ALPHA_POST_MULTIPLIED_BIT_KHR
            : Vk.COMPOSITE_ALPHA_OPAQUE_BIT_KHR;

        var usage = caps.supportedUsageFlags & (Vk.IMAGE_USAGE_COLOR_ATTACHMENT_BIT | Vk.IMAGE_USAGE_TRANSFER_SRC_BIT
                                                | Vk.IMAGE_USAGE_TRANSFER_DST_BIT | Vk.IMAGE_USAGE_SAMPLED_BIT | Vk.IMAGE_USAGE_INPUT_ATTACHMENT_BIT);
        if ((usage & Vk.IMAGE_USAGE_COLOR_ATTACHMENT_BIT) == 0)
            return false;

        var count = Math.Max(caps.minImageCount, 3);
        if (caps.maxImageCount > 0)
            count = Math.Min(count, caps.maxImageCount);

        var old = _swapchain;
        var info = new Vk.SwapchainCreateInfoKHR
        {
            sType = Vk.STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,
            surface = _surface,
            minImageCount = count,
            imageFormat = _format,
            imageColorSpace = Vk.COLOR_SPACE_SRGB_NONLINEAR_KHR,
            imageWidth = (uint)width,
            imageHeight = (uint)height,
            imageArrayLayers = 1,
            imageUsage = usage,
            imageSharingMode = Vk.SHARING_MODE_EXCLUSIVE,
            preTransform = caps.currentTransform,
            compositeAlpha = alpha,
            presentMode = Vk.PRESENT_MODE_FIFO_KHR,
            clipped = 1,
            oldSwapchain = old,
        };
        var result = Vk.vkCreateSwapchainKHR(device, &info, IntPtr.Zero, out var swapchain);
        if (old != 0)
            Vk.vkDestroySwapchainKHR(device, old, IntPtr.Zero);
        _swapchain = 0;
        if (result != Vk.SUCCESS)
            return false;
        _swapchain = swapchain;
        _swapWidth = width;
        _swapHeight = height;

        uint imageCount = 0;
        Vk.vkGetSwapchainImagesKHR(device, swapchain, ref imageCount, null);
        _images = new ulong[imageCount];
        fixed (ulong* images = _images)
            Vk.vkGetSwapchainImagesKHR(device, swapchain, ref imageCount, images);

        _surfaces = new SKSurface[imageCount];
        _targets = new GRBackendRenderTarget[imageCount];
        _textures = new GRBackendTexture[imageCount];
        _args = new SKPaintGLSurfaceEventArgs[imageCount];
        _renderDone = new ulong[imageCount];
        var semaphoreInfo = new Vk.SemaphoreCreateInfo { sType = Vk.STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        for (var i = 0; i < imageCount; i++)
        {
            // the layout the barrier before Skia's commands puts the image in, every frame
            var imageInfo = new GRVkImageInfo
            {
                Image = _images[i],
                ImageTiling = Vk.IMAGE_TILING_OPTIMAL,
                ImageLayout = Vk.IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
                Format = _format,
                ImageUsageFlags = usage,
                SampleCount = 1,
                LevelCount = 1,
                CurrentQueueFamily = _gpu.QueueFamily,
                SharingMode = Vk.SHARING_MODE_EXCLUSIVE,
            };
            _targets[i] = new GRBackendRenderTarget(width, height, imageInfo);
            // a sampled swapchain image is wrapped as a texture, as Skia's own Vulkan window does: Skia may sample the
            // surface it draws to (a snapshot of the canvas used by an effect), and a render-target-only wrap has no
            // texture to sample
            if ((usage & Vk.IMAGE_USAGE_SAMPLED_BIT) != 0)
            {
                _textures[i] = new GRBackendTexture(width, height, imageInfo);
                _surfaces[i] = SKSurface.Create(_gpu.Context, _textures[i], GRSurfaceOrigin.TopLeft, 1, _colorType);
            }
            else
                _surfaces[i] = SKSurface.Create(_gpu.Context, _targets[i], GRSurfaceOrigin.TopLeft, _colorType);
            if (_surfaces[i] == null)
                return false;
            _args[i] = new SKPaintGLSurfaceEventArgs(_surfaces[i], _targets[i], GRSurfaceOrigin.TopLeft, _colorType);
            if (Vk.vkCreateSemaphore(device, &semaphoreInfo, IntPtr.Zero, out _renderDone[i]) != Vk.SUCCESS)
                return false;
        }

        return true;
    }

    private bool RenderFrame()
    {
        var device = _gpu.Device;
        var slot = _frame % FramesInFlight;

        var fence = _fences[slot];
        if (Vk.vkWaitForFences(device, 1, &fence, 1, WaitNanos) != Vk.SUCCESS)
        {
            Fail("a frame did not finish");
            return false;
        }

        var result = Vk.vkAcquireNextImageKHR(device, _swapchain, WaitNanos, _acquired[slot], 0, out var index);
        if (result == Vk.ERROR_OUT_OF_DATE_KHR)
        {
            _recreateSwapchain = true;
            return true;
        }

        if (result == Vk.ERROR_SURFACE_LOST_KHR)
        {
            DestroySurface();
            _recreateSwapchain = true;
            return true;
        }

        if (result != Vk.SUCCESS && result != Vk.SUBOPTIMAL_KHR)
        {
            if (result == Vk.TIMEOUT || result == Vk.NOT_READY)
            {
                RequestRender();
                return true;
            }

            Fail($"cannot acquire a swapchain image ({result})");
            return false;
        }

        if (Vk.vkResetFences(device, 1, &fence) != Vk.SUCCESS)
        {
            Fail("cannot reset a frame fence");
            return false;
        }
        var image = _images[index];

        // The acquired image is first used by Skia: drawn into, sampled or copied (backdrops, readback). Only those
        // stages wait for it, as Skia's own wait does (fragment + transfer): vertex work, a 3D view's frame included,
        // overlaps the display still holding the image.
        const uint imageStages = Vk.PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT | Vk.PIPELINE_STAGE_FRAGMENT_SHADER_BIT | Vk.PIPELINE_STAGE_TRANSFER_BIT;
        if (!Barrier(_before[slot], image, Vk.IMAGE_LAYOUT_UNDEFINED, Vk.IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
            imageStages, 0,
            imageStages, Vk.ACCESS_COLOR_ATTACHMENT_READ_BIT | Vk.ACCESS_COLOR_ATTACHMENT_WRITE_BIT | Vk.ACCESS_SHADER_READ_BIT
                         | Vk.ACCESS_TRANSFER_READ_BIT | Vk.ACCESS_TRANSFER_WRITE_BIT))
        {
            Fail("cannot record the acquire barrier");
            return false;
        }
        var acquired = _acquired[slot];
        var waitStage = imageStages;
        if (!Submit(_before[slot], &acquired, &waitStage, null, 0))
        {
            Fail("cannot submit the acquire barrier");
            return false;
        }

        var surface = _surfaces[index];
        surface.Canvas.Clear(SKColors.Transparent);
        Paint(surface, _args[index]);

        _gpu.Context.Flush(true, false);

        // after Skia: present layout, then the present may start
        if (!Barrier(_after[slot], image, Vk.IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL, Vk.IMAGE_LAYOUT_PRESENT_SRC_KHR,
            imageStages, Vk.ACCESS_COLOR_ATTACHMENT_WRITE_BIT | Vk.ACCESS_TRANSFER_WRITE_BIT,
            Vk.PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0))
        {
            Fail("cannot record the present barrier");
            return false;
        }
        var renderDone = _renderDone[index];
        // nothing is presented when this submit fails: the present would wait on a semaphore never signaled
        if (!Submit(_after[slot], null, null, &renderDone, fence))
        {
            Fail("cannot submit the frame");
            return false;
        }

        var swapchain = _swapchain;
        var present = new Vk.PresentInfoKHR
        {
            sType = Vk.STRUCTURE_TYPE_PRESENT_INFO_KHR,
            waitSemaphoreCount = 1,
            pWaitSemaphores = &renderDone,
            swapchainCount = 1,
            pSwapchains = &swapchain,
            pImageIndices = &index,
        };
        result = Vk.vkQueuePresentKHR(_gpu.Queue, &present);
        _frame++;

        if (result == Vk.ERROR_OUT_OF_DATE_KHR || result == Vk.SUBOPTIMAL_KHR)
            _recreateSwapchain = true;
        else if (result == Vk.ERROR_SURFACE_LOST_KHR)
        {
            // the window went away under the swapchain: a new Vulkan surface is made for the window, Vulkan stays on
            DestroySurface();
            _recreateSwapchain = true;
        }
        else if (result != Vk.SUCCESS)
        {
            Fail($"cannot present ({result})");
            return false;
        }

        return true;
    }

    private void Paint(SKSurface surface, SKPaintGLSurfaceEventArgs args)
    {
        var canvas = surface.Canvas;
        var restore = canvas.Save();
        try
        {
            if (IgnorePixelScaling)
            {
                canvas.Scale(_density);
                var size = new SKSizeI((int)(args.Info.Width / _density), (int)(args.Info.Height / _density));
                args = new SKPaintGLSurfaceEventArgs(args.Surface, args.BackendRenderTarget, args.Origin, args.Info.WithSize(size), args.Info);
            }

            PaintSurface?.Invoke(this, args);
        }
        catch (Exception e)
        {
            // the frame is still finished (canvas restored, submitted, presented): no Vulkan object is left mid-use
            _paintError ??= ExceptionDispatchInfo.Capture(e);
        }
        finally
        {
            canvas.RestoreToCount(restore);
        }
    }

    private bool Barrier(IntPtr commandBuffer, ulong image, uint oldLayout, uint newLayout,
        uint srcStage, uint srcAccess, uint dstStage, uint dstAccess)
    {
        if (Vk.vkResetCommandBuffer(commandBuffer, 0) != Vk.SUCCESS)
            return false;
        var begin = new Vk.CommandBufferBeginInfo
        {
            sType = Vk.STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
            flags = Vk.COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT,
        };
        if (Vk.vkBeginCommandBuffer(commandBuffer, &begin) != Vk.SUCCESS)
            return false;
        var barrier = new Vk.ImageMemoryBarrier
        {
            sType = Vk.STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER,
            srcAccessMask = srcAccess,
            dstAccessMask = dstAccess,
            oldLayout = oldLayout,
            newLayout = newLayout,
            srcQueueFamilyIndex = Vk.QUEUE_FAMILY_IGNORED,
            dstQueueFamilyIndex = Vk.QUEUE_FAMILY_IGNORED,
            image = image,
            aspectMask = Vk.IMAGE_ASPECT_COLOR_BIT,
            levelCount = 1,
            layerCount = 1,
        };
        Vk.vkCmdPipelineBarrier(commandBuffer, srcStage, dstStage, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, 1, &barrier);
        return Vk.vkEndCommandBuffer(commandBuffer) == Vk.SUCCESS;
    }

    private bool Submit(IntPtr commandBuffer, ulong* wait, uint* waitStage, ulong* signal, ulong fence)
    {
        var submit = new Vk.SubmitInfo
        {
            sType = Vk.STRUCTURE_TYPE_SUBMIT_INFO,
            waitSemaphoreCount = wait != null ? 1u : 0u,
            pWaitSemaphores = wait,
            pWaitDstStageMask = waitStage,
            commandBufferCount = 1,
            pCommandBuffers = &commandBuffer,
            signalSemaphoreCount = signal != null ? 1u : 0u,
            pSignalSemaphores = signal,
        };
        return Vk.vkQueueSubmit(_gpu.Queue, 1, &submit, fence) == Vk.SUCCESS;
    }

    private void DestroySwapchainImages()
    {
        foreach (var surface in _surfaces)
            surface?.Dispose();
        foreach (var target in _targets)
            target?.Dispose();
        foreach (var texture in _textures)
            texture?.Dispose();
        _textures = Array.Empty<GRBackendTexture>();
        _surfaces = Array.Empty<SKSurface>();
        _targets = Array.Empty<GRBackendRenderTarget>();
        _args = Array.Empty<SKPaintGLSurfaceEventArgs>();

        if (_gpu != null)
            foreach (var semaphore in _renderDone)
                if (semaphore != 0)
                    Vk.vkDestroySemaphore(_gpu.Device, semaphore, IntPtr.Zero);
        _renderDone = Array.Empty<ulong>();
        _images = Array.Empty<ulong>();
    }

    /// <summary>Swapchain and Vulkan surface go; the device and its Skia context stay for the next window.</summary>
    private void DestroySurface()
    {
        if (_gpu == null)
            return;

        Vk.vkDeviceWaitIdle(_gpu.Device);
        DestroySwapchainImages();
        if (_swapchain != 0)
        {
            Vk.vkDestroySwapchainKHR(_gpu.Device, _swapchain, IntPtr.Zero);
            _swapchain = 0;
        }

        if (_surface != 0)
        {
            Vk.vkDestroySurfaceKHR(_gpu.Instance, _surface, IntPtr.Zero);
            _surface = 0;
        }
    }

    private void DestroyAll()
    {
        if (_gpu == null)
            return;

        DestroySurface();
        var device = _gpu.Device;
        for (var i = 0; i < FramesInFlight; i++)
        {
            if (_acquired[i] != 0)
                Vk.vkDestroySemaphore(device, _acquired[i], IntPtr.Zero);
            if (_fences[i] != 0)
                Vk.vkDestroyFence(device, _fences[i], IntPtr.Zero);
            _acquired[i] = 0;
            _fences[i] = 0;
        }

        if (_commandPool != 0)
            Vk.vkDestroyCommandPool(device, _commandPool, IntPtr.Zero);
        _commandPool = 0;

        // the device is kept for the next window, never destroyed here: Skia objects made with it (control caches,
        // imported images) can outlive the window and are freed later, also by the Finalizer, through this device
        if (VulkanGpu.IsAvailable)
            _gpu.Park();
        else
            _gpu.Quarantine();
        _gpu = null;
    }

    private static void PostToMain(Action action)
    {
        new global::Android.OS.Handler(global::Android.OS.Looper.MainLooper!).Post(action);
    }

    #endregion
}
