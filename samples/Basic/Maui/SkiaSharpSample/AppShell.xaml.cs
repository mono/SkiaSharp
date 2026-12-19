using Microsoft.Maui.Controls;

namespace SkiaSharpSample;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();

		var backendIndex = (int)App.DefaultGpuBackend;
		if (App.DefaultGpuBackend != GpuBackend.PlatformDefault &&
			(uint)backendIndex < (uint)gpuTab.Items.Count)
		{
			gpuTab.CurrentItem = gpuTab.Items[backendIndex];
		}

		if (App.DefaultPage != SamplePage.Cpu)
			CurrentItem = Items[(int)App.DefaultPage];
	}
}
