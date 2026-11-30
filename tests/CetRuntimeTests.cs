using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Xunit;

namespace SkiaSharp.Tests
{
	public class CetRuntimeTests
	{
		private readonly ITestOutputHelper output;

		public CetRuntimeTests(ITestOutputHelper output) => this.output = output;

		[Fact]
		public void RecordsPolicyAndLoadedNativeLibraries()
		{
			Assert.SkipWhen(string.IsNullOrWhiteSpace(CetPolicyFixture.Mode), "CET test mode was not requested.");

			output.WriteLine(CetPolicyFixture.GetVerifiedStatus());
			using var paint = new SKPaint();
			using var buffer = new HarfBuzzSharp.Buffer();
			ReportModule("libSkiaSharp.dll");
			ReportModule("libHarfBuzzSharp.dll");
		}

		private void ReportModule(string name)
		{
			using var process = Process.GetCurrentProcess();
			var modules = process.Modules.Cast<ProcessModule>()
				.Where(module => string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase))
				.ToArray();
			var path = Assert.Single(modules).FileName;
			using var file = File.OpenRead(path);
			using var sha256 = SHA256.Create();
			var hash = BitConverter.ToString(sha256.ComputeHash(file)).Replace("-", "");
			output.WriteLine($"{name}: path={path}, SHA256={hash}");

			var sourceDirectory = Environment.GetEnvironmentVariable("SKIASHARP_TEST_CET_NATIVE_DIR");
			if (!string.IsNullOrWhiteSpace(sourceDirectory)) {
				var sourcePath = Path.Combine(sourceDirectory, name);
				using var source = File.OpenRead(sourcePath);
				var sourceHash = BitConverter.ToString(sha256.ComputeHash(source)).Replace("-", "");
				output.WriteLine($"{name} source: path={sourcePath}, SHA256={sourceHash}");
				Assert.Equal(sourceHash, hash);
			}
		}
	}
}
