using System.Windows;
using WebDeza.Imaging;
using WebDeza.ViewModels;
using WebDeza.Views.Canvas;

namespace WebDeza.Tests.Views;

/// <summary>キャンバスの、指定の倍率へのズーム（設計書 F-03。V56。実装計画書 23-1）。画面に出さず、大きさだけ決めて確かめる</summary>
public class EditorCanvasZoomTests
{
    private static readonly Size Viewport = new(1000, 600);

    private static EditorCanvas CreateCanvas(int imageWidth = 4000, int imageHeight = 3000)
    {
        var image = ImageBuffer.Create(imageWidth, imageHeight, new byte[imageWidth * imageHeight * 4]);
        var canvas = new EditorCanvas { Image = DisplayImage.Create(image) };
        canvas.Measure(Viewport);
        canvas.Arrange(new Rect(Viewport));
        return canvas;
    }

    private static double Percent(EditorCanvas canvas) => canvas.View.ZoomPercent(canvas.DpiScale);

    [Fact]
    public void ZoomToPercent_SetsPercentAndKeepsCenter()
    {
        RunSta(() =>
        {
            var canvas = CreateCanvas();
            var center = new Point(Viewport.Width / 2, Viewport.Height / 2);
            var before = canvas.View.ViewToImage(center);

            canvas.ZoomToPercent(150);

            Assert.False(canvas.IsFit);
            Assert.Equal(150, Percent(canvas), 9);
            var after = canvas.View.ViewToImage(center);
            double tolerance = 1 / canvas.View.Scale; // 物理ピクセルにそろえる分だけずれてよい
            Assert.Equal(before.X, after.X, tolerance);
            Assert.Equal(before.Y, after.Y, tolerance);
        });
    }

    [Fact]
    public void ZoomToPercent_OutOfRange_IsClampedToCanvasRange()
    {
        RunSta(() =>
        {
            var canvas = CreateCanvas();
            double dpiScale = canvas.DpiScale;
            var fit = ViewTransform.Fit(Viewport, 4000, 3000, dpiScale, EditorCanvas.FitMargin);
            var range = ViewTransform.PercentRange(fit.Scale, dpiScale);

            canvas.ZoomToPercent(99999);
            Assert.Equal(3200, Percent(canvas), 9);

            canvas.ZoomToPercent(0.001);
            Assert.Equal(range.Min, Percent(canvas), 9);
        });
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ZoomToPercent_NotPositiveOrNotFinite_DoesNothing(double percent)
    {
        RunSta(() =>
        {
            var canvas = CreateCanvas();

            canvas.ZoomToPercent(percent);

            Assert.True(canvas.IsFit);
        });
    }

    [Fact]
    public void Zoom_Request_IsRoutedByAction()
    {
        RunSta(() =>
        {
            var canvas = CreateCanvas();

            canvas.Zoom(ZoomRequest.ToPercent(200));
            Assert.Equal(200, Percent(canvas), 9);

            canvas.Zoom(new ZoomRequest(ZoomAction.In));
            Assert.Equal(250, Percent(canvas), 9);

            canvas.Zoom(new ZoomRequest(ZoomAction.Fit));
            Assert.True(canvas.IsFit);

            canvas.Zoom(ZoomAction.ToPercent); // 倍率の無い ToPercent は何もしない
            Assert.True(canvas.IsFit);
        });
    }

    [Fact]
    public void ZoomToPercent_WithoutImage_DoesNothing()
    {
        RunSta(() =>
        {
            var canvas = new EditorCanvas();
            canvas.Measure(Viewport);
            canvas.Arrange(new Rect(Viewport));

            canvas.ZoomToPercent(150);

            Assert.True(canvas.IsFit);
            Assert.Equal(default, canvas.View);
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
