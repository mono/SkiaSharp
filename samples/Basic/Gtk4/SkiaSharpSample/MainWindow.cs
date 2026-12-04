using System;
using System.IO;
using Gtk;

namespace SkiaSharpSample;

[GObject.Subclass<Gtk.ApplicationWindow>]
public partial class MainWindow
{
	public static SamplePage DefaultPage { get; set; } = SamplePage.Cpu;

	public static new MainWindow New(Application application)
	{
		var app = NewWithProperties([]);
		app.Application = application;
		
		return app;
	}

	partial void Initialize()
	{
		Title = "SkiaSharp on Gtk4";
		SetDefaultSize(1024, 768);

		var builder = LoadBuilder("MainWindow.ui");
		var rootBox = (Box)builder.GetObject("rootBox");
		Child = rootBox;

		var contentStack = (Stack)builder.GetObject("contentStack");

		// Add pages
		var cpuPage = CpuPage.New();
		contentStack.AddTitled(cpuPage, "cpu", "CPU Canvas");

		var gpuPage = GpuPage.New();
		contentStack.AddTitled(gpuPage, "gpu", "GPU Canvas");

		var drawingPage = DrawingPage.New();
		contentStack.AddTitled(drawingPage, "drawing", "Drawing");

		contentStack.SetVisibleChildName(DefaultPage switch
		{
			SamplePage.Gpu => "gpu",
			SamplePage.Drawing => "drawing",
			_ => "cpu",
		});
	}

	public static Builder LoadBuilder(string filename)
	{
		var path = Path.Combine(AppContext.BaseDirectory, filename);
		return Builder.NewFromFile(path);
	}
}
