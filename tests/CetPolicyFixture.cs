using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;

[assembly: AssemblyFixture(typeof(SkiaSharp.Tests.CetPolicyFixture))]

namespace SkiaSharp.Tests
{
	internal sealed class CetPolicyFixture
	{
		private const int ProcessUserShadowStackPolicy = 15;
		private const uint EnableUserShadowStack = 1u << 0;
		private const uint AuditUserShadowStack = 1u << 1;
		private const uint EnableUserShadowStackStrictMode = 1u << 4;
		private const string ModeKey = "SkiaSharp.Tests.CetMode";

		public CetPolicyFixture() => Configure();

		public static string Mode
		{
			get {
				var mode = typeof(CetPolicyFixture).Assembly
					.GetCustomAttributes<AssemblyMetadataAttribute>()
					.FirstOrDefault(attribute => attribute.Key == ModeKey)?.Value;
				return string.IsNullOrWhiteSpace(mode) ? Environment.GetEnvironmentVariable("SKIASHARP_TEST_CET_MODE") : mode;
			}
		}

		public static void Configure()
		{
			var mode = Mode;
			if (string.IsNullOrWhiteSpace(mode))
				return;

			if (mode != "compatibility" && mode != "strict")
				throw new InvalidOperationException($"Unknown CET test mode '{mode}'; use 'compatibility' or 'strict'.");
			if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.ProcessArchitecture != Architecture.X64)
				throw new InvalidOperationException("CET test mode requires a Windows x64 test process.");

			var flags = GetPolicy();
			Report(flags);
			RequireEnforcement(flags);
			if (mode == "strict" && (flags & EnableUserShadowStackStrictMode) == 0) {
				var strictFlags = flags | EnableUserShadowStackStrictMode;
				if (!SetProcessMitigationPolicy(ProcessUserShadowStackPolicy, ref strictFlags, (UIntPtr)sizeof(uint)))
					throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not enable strict user shadow stacks for the test process.");
				flags = GetPolicy();
				Report(flags);
				RequireEnforcement(flags);
				if ((flags & EnableUserShadowStackStrictMode) == 0)
					throw new InvalidOperationException("Strict user shadow stacks were requested but are not enabled.");
			}
		}

		private static uint GetPolicy()
		{
			if (!GetProcessMitigationPolicy(GetCurrentProcess(), ProcessUserShadowStackPolicy, out var flags, (UIntPtr)sizeof(uint)))
				throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not query user shadow stacks for the test process.");
			return flags;
		}

		private static void RequireEnforcement(uint flags)
		{
			if ((flags & EnableUserShadowStack) == 0)
				throw new InvalidOperationException("User shadow stacks are not enabled for the test process. Start a CET-compatible apphost on a supported Windows x64 host.");
			if ((flags & AuditUserShadowStack) != 0)
				throw new InvalidOperationException("User shadow stacks are in audit-only mode; the test requires enforcement.");
		}

		private static void Report(uint flags) =>
			Console.WriteLine(Describe(flags));

		public static string GetVerifiedStatus()
		{
			var flags = GetPolicy();
			RequireEnforcement(flags);
			if (Mode == "strict" && (flags & EnableUserShadowStackStrictMode) == 0)
				throw new InvalidOperationException("Strict user shadow stacks were requested but are not enabled.");
			return Describe(flags);
		}

		private static string Describe(uint flags) =>
			$"CET test process: enabled={(flags & EnableUserShadowStack) != 0}, strict={(flags & EnableUserShadowStackStrictMode) != 0}, audit={(flags & AuditUserShadowStack) != 0}, flags=0x{flags:X8}";

		[DllImport("kernel32.dll")]
		private static extern IntPtr GetCurrentProcess();

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetProcessMitigationPolicy(IntPtr process, int policy, out uint buffer, UIntPtr length);

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetProcessMitigationPolicy(int policy, ref uint buffer, UIntPtr length);
	}
}
