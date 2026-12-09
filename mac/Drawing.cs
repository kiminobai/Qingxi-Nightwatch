using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Drawing
{
    enum GraphicsUnit { Pixel }
    enum FontStyle { Regular, Bold }

    sealed class StringFormat
    {
        public static readonly StringFormat GenericTypographic = new StringFormat();
    }

    sealed class Font : IDisposable
    {
        internal readonly IntPtr Handle;
        public Font(string name, float size, FontStyle style, GraphicsUnit unit)
        {
            Handle = Quartz.q_font(size, style == FontStyle.Bold ? 1 : 0, name == "SimSun" ? 1 : 0);
        }
        public void Dispose() => Quartz.q_font_release(Handle);
    }

    sealed class Pen : IDisposable
    {
        internal readonly Color Color;
        internal readonly float Width;
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public float[] DashPattern { get; set; }

        public Pen(Color color, float width) { Color = color; Width = width; }
        public void Dispose() { }
    }

    sealed class SolidBrush : IDisposable
    {
        internal readonly Color Color;
        public SolidBrush(Color color) { Color = color; }
        public void Dispose() { }
    }

    sealed class Bitmap : IDisposable
    {
        internal IntPtr Handle { get; private set; }
        public int Width { get; }
        public int Height { get; }
        public Size Size => new Size(Width, Height);

        public Bitmap(int width, int height, PixelFormat format = PixelFormat.Format32bppPArgb)
        {
            Width = width;
            Height = height;
            Handle = Quartz.q_bitmap(width, height);
            if (Handle == IntPtr.Zero) throw new InvalidOperationException("无法创建绘图缓冲区。");
        }

        public Bitmap(Stream stream)
        {
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            byte[] data = buffer.ToArray();
            Handle = Quartz.q_bitmap_decode(data, data.Length, out int width, out int height);
            if (Handle == IntPtr.Zero) throw new InvalidDataException("无法读取游戏图像。");
            Width = width;
            Height = height;
        }

        public Bitmap(Bitmap source) : this(source.Width, source.Height)
        {
            using var g = Graphics.FromImage(this);
            g.DrawImage(source, 0, 0, Width, Height);
        }

        public void Save(string path, ImageFormat format)
        {
            if (Quartz.q_png(Handle, path) == 0) throw new IOException("无法写入图像 " + path);
        }

        public void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            Quartz.q_bitmap_release(Handle);
            Handle = IntPtr.Zero;
        }
    }

    sealed class Graphics : IDisposable
    {
        readonly IntPtr context;
        readonly TransformData initial;
        readonly SizeF bounds;

        internal Graphics(IntPtr context, SizeF size)
        {
            this.context = context;
            initial = Quartz.CGContextGetCTM(context);
            bounds = size;
            Quartz.CGContextSaveGState(context);
        }

        public static Graphics FromImage(Bitmap bitmap) => new Graphics(Quartz.q_bitmap_context(bitmap.Handle), bitmap.Size);
        public InterpolationMode InterpolationMode
        {
            set => Quartz.CGContextSetInterpolationQuality(context, value == InterpolationMode.NearestNeighbor ? 1 : 3);
        }
        public CompositingMode CompositingMode
        {
            set => Quartz.CGContextSetBlendMode(context, value == CompositingMode.SourceCopy ? 17 : 0);
        }
        public SmoothingMode SmoothingMode { set => Quartz.CGContextSetShouldAntialias(context, 1); }
        public PixelOffsetMode PixelOffsetMode { set { } }
        public TextRenderingHint TextRenderingHint { set { } }
        public Matrix Transform
        {
            get
            {
                var current = Quartz.CGContextGetCTM(context);
                return new Matrix(Quartz.CGAffineTransformConcat(current, Quartz.CGAffineTransformInvert(initial)));
            }
        }

        public void Dispose() => Quartz.CGContextRestoreGState(context);
        public GraphicsState Save()
        {
            Quartz.CGContextSaveGState(context);
            return default;
        }
        public void Restore(GraphicsState state) => Quartz.CGContextRestoreGState(context);
        public void ResetTransform()
        {
            var current = Quartz.CGContextGetCTM(context);
            Quartz.CGContextConcatCTM(context, Quartz.CGAffineTransformConcat(initial, Quartz.CGAffineTransformInvert(current)));
        }
        public void TranslateTransform(float x, float y) => Quartz.CGContextTranslateCTM(context, x, y);
        public void ScaleTransform(float x, float y) => Quartz.CGContextScaleCTM(context, x, y);
        public void RotateTransform(float degrees) => Quartz.CGContextRotateCTM(context, degrees * Math.PI / 180);
        public void SetClip(RectangleF box, CombineMode mode) => Quartz.CGContextClipToRect(context, new NativeRect(box));

        public void Clear(Color color) => Quartz.q_rect(context, color.ToArgb(), 0, 0, bounds.Width, bounds.Height, 1);
        public void FillRectangle(SolidBrush brush, float x, float y, float w, float h) =>
            Quartz.q_rect(context, brush.Color.ToArgb(), x, y, w, h, 0);
        public void FillRectangle(LinearGradientBrush brush, RectangleF box) =>
            Quartz.q_gradient(context, brush.Start.ToArgb(), brush.End.ToArgb(), box.X, box.Y, box.Width, box.Height, brush.Angle);
        public void FillEllipse(SolidBrush brush, float x, float y, float w, float h) =>
            Quartz.q_ellipse(context, brush.Color.ToArgb(), x, y, w, h);

        void Stroke(Pen pen)
        {
            Quartz.q_pen(context, pen.Color.ToArgb(), pen.Width, pen.StartCap == LineCap.Round ? 1 : 0,
                pen.DashPattern, pen.DashPattern?.Length ?? 0);
        }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h)
        {
            Stroke(pen);
            Quartz.CGContextStrokeRect(context, new NativeRect(x, y, w, h));
        }
        public void DrawEllipse(Pen pen, float x, float y, float w, float h)
        {
            Stroke(pen);
            Quartz.CGContextStrokeEllipseInRect(context, new NativeRect(x, y, w, h));
        }
        public void DrawArc(Pen pen, float x, float y, float w, float h, float start, float sweep)
        {
            Stroke(pen);
            Quartz.q_arc(context, x, y, w, h, start, sweep);
        }
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
        {
            Stroke(pen);
            Quartz.CGContextBeginPath(context);
            Quartz.CGContextMoveToPoint(context, x1, y1);
            Quartz.CGContextAddLineToPoint(context, x2, y2);
            Quartz.CGContextStrokePath(context);
        }
        public void DrawLine(Pen pen, PointF start, PointF end) => DrawLine(pen, start.X, start.Y, end.X, end.Y);
        public void DrawPolygon(Pen pen, PointF[] points)
        {
            Stroke(pen);
            Quartz.q_path(context, points, points.Length, 1, 0, 0, 0);
        }
        public void FillPolygon(SolidBrush brush, PointF[] points) =>
            Quartz.q_path(context, points, points.Length, 1, 1, brush.Color.ToArgb(), 0);
        public void DrawCurve(Pen pen, PointF[] points, float tension)
        {
            Stroke(pen);
            Quartz.q_path(context, points, points.Length, 0, 0, 0, tension);
        }

        public void DrawImage(Bitmap bitmap, RectangleF destination) =>
            DrawImage(bitmap, destination, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
        public void DrawImage(Bitmap bitmap, float x, float y, float width, float height) =>
            DrawImage(bitmap, new RectangleF(x, y, width, height));
        public void DrawImage(Bitmap bitmap, RectangleF destination, int x, int y, int w, int h, GraphicsUnit unit) =>
            Quartz.q_blit(context, bitmap.Handle, destination.X, destination.Y, destination.Width, destination.Height, x, y, w, h);

        public void DrawString(string text, Font font, SolidBrush brush, float x, float y, StringFormat format) =>
            Quartz.q_text(context, text, font.Handle, brush.Color.ToArgb(), x, y, 0, 0, 1);
        public void DrawString(string text, Font font, SolidBrush brush, RectangleF box) =>
            Quartz.q_text(context, text, font.Handle, brush.Color.ToArgb(), box.X, box.Y, box.Width, box.Height, 2);
        public SizeF MeasureString(string text, Font font, int width, StringFormat format) =>
            new SizeF(Quartz.q_text(context, text, font.Handle, 0, 0, 0, 0, 0, 0), 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly struct NativeRect
    {
        public readonly double X, Y, Width, Height;
        public NativeRect(double x, double y, double width, double height)
        {
            X = x; Y = y; Width = width; Height = height;
        }
        public NativeRect(RectangleF box) : this(box.X, box.Y, box.Width, box.Height) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly struct TransformData
    {
        public readonly double A, B, C, D, X, Y;
    }

    static class Quartz
    {
        const string Core = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        const string Native = "libQingxiMac.dylib";

        [DllImport(Core)] internal static extern void CGContextSaveGState(IntPtr c);
        [DllImport(Core)] internal static extern void CGContextRestoreGState(IntPtr c);
        [DllImport(Core)] internal static extern void CGContextTranslateCTM(IntPtr c, double x, double y);
        [DllImport(Core)] internal static extern void CGContextScaleCTM(IntPtr c, double x, double y);
        [DllImport(Core)] internal static extern void CGContextRotateCTM(IntPtr c, double angle);
        [DllImport(Core)] internal static extern void CGContextConcatCTM(IntPtr c, TransformData matrix);
        [DllImport(Core)] internal static extern TransformData CGContextGetCTM(IntPtr c);
        [DllImport(Core)] internal static extern TransformData CGAffineTransformInvert(TransformData matrix);
        [DllImport(Core)] internal static extern TransformData CGAffineTransformConcat(TransformData first, TransformData second);
        [DllImport(Core)] internal static extern void CGContextSetInterpolationQuality(IntPtr c, int value);
        [DllImport(Core)] internal static extern void CGContextSetShouldAntialias(IntPtr c, byte value);
        [DllImport(Core)] internal static extern void CGContextSetBlendMode(IntPtr c, int value);
        [DllImport(Core)] internal static extern void CGContextClipToRect(IntPtr c, NativeRect box);
        [DllImport(Core)] internal static extern void CGContextStrokeRect(IntPtr c, NativeRect box);
        [DllImport(Core)] internal static extern void CGContextStrokeEllipseInRect(IntPtr c, NativeRect box);
        [DllImport(Core)] internal static extern void CGContextBeginPath(IntPtr c);
        [DllImport(Core)] internal static extern void CGContextMoveToPoint(IntPtr c, double x, double y);
        [DllImport(Core)] internal static extern void CGContextAddLineToPoint(IntPtr c, double x, double y);
        [DllImport(Core)] internal static extern void CGContextStrokePath(IntPtr c);

        [DllImport(Native)] internal static extern IntPtr q_bitmap(int width, int height);
        [DllImport(Native)] internal static extern IntPtr q_bitmap_context(IntPtr bitmap);
        [DllImport(Native)] internal static extern void q_bitmap_release(IntPtr bitmap);
        [DllImport(Native)] internal static extern IntPtr q_bitmap_decode(byte[] data, int length, out int width, out int height);
        [DllImport(Native)] internal static extern int q_png(IntPtr bitmap, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);
        [DllImport(Native)] internal static extern void q_blit(IntPtr c, IntPtr bitmap, float x, float y, float w, float h, float sx, float sy, float sw, float sh);
        [DllImport(Native)] internal static extern void q_rect(IntPtr c, int color, float x, float y, float w, float h, int clear);
        [DllImport(Native)] internal static extern void q_ellipse(IntPtr c, int color, float x, float y, float w, float h);
        [DllImport(Native)] internal static extern void q_gradient(IntPtr c, int start, int end, float x, float y, float w, float h, float angle);
        [DllImport(Native)] internal static extern void q_pen(IntPtr c, int color, float width, int round, float[] dash, int count);
        [DllImport(Native)] internal static extern void q_path(IntPtr c, PointF[] points, int count, int close, int fill, int color, float tension);
        [DllImport(Native)] internal static extern void q_arc(IntPtr c, float x, float y, float w, float h, float start, float sweep);
        [DllImport(Native)] internal static extern IntPtr q_font(float size, int bold, int serif);
        [DllImport(Native)] internal static extern void q_font_release(IntPtr font);
        [DllImport(Native)] internal static extern float q_text(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string text,
            IntPtr font, int color, float x, float y, float w, float h, int mode);
    }
}

namespace System.Drawing.Drawing2D
{
    enum SmoothingMode { AntiAlias }
    enum PixelOffsetMode { HighQuality, Half }
    enum CombineMode { Intersect }
    enum LineCap { Flat, Round }
    enum InterpolationMode { NearestNeighbor, HighQualityBilinear, HighQualityBicubic, Bilinear }
    enum CompositingMode { SourceOver, SourceCopy }
    readonly struct GraphicsState { }

    sealed class Matrix : IDisposable
    {
        readonly TransformData value;
        internal Matrix(TransformData value) { this.value = value; }
        public float[] Elements => new[] { (float)value.A, (float)value.B, (float)value.C, (float)value.D, OffsetX, OffsetY };
        public float OffsetX => (float)value.X;
        public float OffsetY => (float)value.Y;
        public void Dispose() { }
    }

    sealed class LinearGradientBrush : IDisposable
    {
        internal readonly Color Start, End;
        internal readonly float Angle;
        public LinearGradientBrush(RectangleF box, Color start, Color end, float angle)
        {
            Start = start; End = end; Angle = angle;
        }
        public void Dispose() { }
    }
}

namespace System.Drawing.Text { enum TextRenderingHint { AntiAliasGridFit } }
namespace System.Drawing.Imaging { enum PixelFormat { Format32bppPArgb } enum ImageFormat { Png } }
