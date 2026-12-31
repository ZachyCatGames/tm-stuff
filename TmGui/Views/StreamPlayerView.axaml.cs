using System.Security.Principal;
using Avalonia.Controls;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Media;
using System.Drawing;
using Avalonia.Skia;
using Avalonia;
using SkiaSharp;
using System;
using TmGui.ViewModels;
using Avalonia.Threading;
using TmGui.Services.RemoteVideo;
using System.Net;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.VisualBasic;

namespace TmGui.Views;

// TODO: this should probably be a control
public partial class StreamPlayerView : Control
{
    private class DrawOperation : ICustomDrawOperation
    {
        private SKBitmap bmap;

        public Rect Bounds { get; }

        public DrawOperation(Rect bounds, SKBitmap bmap)
        {
            Bounds = bounds;
            this.bmap = bmap;
        }

        public void Render(ImmediateDrawingContext context)
        {
            if (this.bmap.ByteCount == 0)
                return;

            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature is null) return;

            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;


            canvas.DrawBitmap(this.bmap, 0, 0);

            // Use full SkiaSharp API
            /*
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2,
                Color = SKColors.DodgerBlue
            };

            var path = new SKPath();
            path.MoveTo(0, (float)Bounds.Height);
            path.LineTo((float)Bounds.Width * 0.25f, (float)Bounds.Height * 0.6f);
            path.LineTo((float)Bounds.Width * 0.5f, (float)Bounds.Height * 0.8f);
            path.LineTo((float)Bounds.Width * 0.75f, (float)Bounds.Height * 0.2f);
            path.LineTo((float)Bounds.Width, (float)Bounds.Height * 0.4f);

            canvas.DrawPath(path, paint);
            */
        }

        public bool HitTest(Avalonia.Point p) => Bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }
    }

    //private SKBitmap bitmap1;
    //private SKBitmap bitmap2;


    public StreamPlayerView()
    {
        this.InitializeComponent();

        /* Initialize both bitmaps. */
        /*
        int width = 1280;
        int height = 720;
        this.bitmap1 = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        this.bitmap2 = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        this.CurrentBitmap = this.bitmap2;

        unsafe
        {
            uint* p1 = (uint*)this.bitmap1.GetPixels().ToPointer();
            for (int i = 0; i < width * height; i++)
                p1[i] = 0xFF0000FF;

            p1 = (uint*)this.bitmap2.GetPixels().ToPointer();
            for (int i = 0; i < width * height; i++)
                p1[i] = 0xFF00FF00;
        }
        */
    }

    private SKBitmap bitmap = new();

    StreamPlayerViewModel? curVm = null;

    public override void Render(DrawingContext context)
    {
        if (this.DataContext is not StreamPlayerViewModel vm)
            return;

        if (vm.Player == null)
            return;

        /* Grab new frame. */
        var f = vm.Player.DecodeFrame();
        if (f.Linesize > 0)
        {
            var imageInfo = new SKImageInfo(StreamInfo.VideoWidth, StreamInfo.VideoHeight, SKColorType.Rgba8888);
            this.bitmap.InstallPixels(imageInfo, f.Pixels, f.Linesize);
        }
        //this.bitmap = this.bitmap == this.bitmap2 ? this.bitmap1 : this.bitmap2;

        context.Custom(new DrawOperation(new Rect(Bounds.Size), this.bitmap));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        this.curVm?.ClearControl();
        this.curVm = null;

        if (this.DataContext is StreamPlayerViewModel vm)
        {
            this.curVm = vm;
            vm.SetControl(this);
        }

        base.OnDataContextChanged(e);
    }
}