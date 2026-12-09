using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace System.Windows.Forms
{
    enum Keys
    {
        None = 0, Enter = 13, Escape = 27, Space = 32, PageUp = 33, PageDown = 34,
        Left = 37, Up, Right, Down, D0 = '0', D9 = '9',
        A = 'A', B, C, D, E, F, G, H, I, J, K, L, M, N, Q = 'Q', R, S, T, U, V, W, X, Z = 'Z',
        NumPad0 = 96, NumPad9 = 105, F1 = 112, F2, F3, F5 = 116, F9 = 120,
        KeyCode = 0xffff, Shift = 0x10000, Control = 0x20000, Alt = 0x40000, Modifiers = 0x70000
    }

    enum MouseButtons { Left = 1, Right, Middle }
    enum FormStartPosition { CenterScreen }
    enum FormWindowState { Normal, Minimized }
    enum CloseReason { UserClosing, WindowsShutDown }
    enum AutoScaleMode { None }
    [Flags]
    enum ControlStyles { AllPaintingInWmPaint = 1, UserPaint = 2, OptimizedDoubleBuffer = 4, ResizeRedraw = 8 }
    enum MessageBoxButtons { YesNo }
    enum MessageBoxIcon { Warning }
    enum MessageBoxDefaultButton { Button2 }
    enum DialogResult { Yes, No }

    static class Cursors
    {
        public const int Default = 0, Cross = 1, Hand = 2, SizeAll = 3;
    }

    static class Screen
    {
        public static Rectangle WorkingArea
        {
            get
            {
                MacWindow.Screen(out int width, out int height);
                return new Rectangle(0, 0, width, height);
            }
        }

        public static Display PrimaryScreen { get; } = new Display();
        public sealed class Display { public Rectangle WorkingArea => Screen.WorkingArea; }
    }

    sealed class Timer : IDisposable
    {
        public int Interval { get; set; }
        public bool Enabled { get; private set; }
        public event EventHandler Tick;
        public void Start() { Enabled = true; }
        public void Pulse() { if (Enabled) Tick?.Invoke(this, EventArgs.Empty); }
        public void Dispose() { Enabled = false; }
    }

    readonly struct Message
    {
        public IntPtr LParam { get; init; }
    }

    sealed class PaintEventArgs : EventArgs
    {
        public PaintEventArgs(Graphics graphics) { Graphics = graphics; }
        public Graphics Graphics { get; }
    }

    sealed class MouseEventArgs : EventArgs
    {
        public MouseEventArgs(Point location, MouseButtons button, int clicks)
        {
            Location = location;
            Button = button;
            Clicks = clicks;
        }
        public Point Location { get; }
        public MouseButtons Button { get; }
        public int Clicks { get; }
    }

    sealed class KeyEventArgs : EventArgs
    {
        public KeyEventArgs(Keys keyCode) { KeyCode = keyCode; }
        public Keys KeyCode { get; }
    }

    sealed class FormClosingEventArgs : EventArgs
    {
        public bool Cancel { get; set; }
        public CloseReason CloseReason => CloseReason.UserClosing;
    }

    static class MessageBox
    {
        public static DialogResult Show(Form owner, string body, string title, MessageBoxButtons buttons,
            MessageBoxIcon icon, MessageBoxDefaultButton defaultButton)
        {
            return MacWindow.Confirm(body, title) != 0 ? DialogResult.Yes : DialogResult.No;
        }
    }

    static class Application
    {
        public static void Run(Form form)
        {
            using (form) form.Run();
        }
    }

    abstract class Form : IDisposable
    {
        bool capture;
        protected abstract Timer FrameTimer { get; }
        protected FormWindowState WindowState => MacWindow.IsMinimized() != 0 ? FormWindowState.Minimized : FormWindowState.Normal;
        public string Text { get; set; }
        public Color BackColor { get; set; }
        public FormStartPosition StartPosition { get; set; }
        public Size ClientSize { get; set; }
        public Size MinimumSize { get; set; }
        public AutoScaleMode AutoScaleMode { get; set; }
        protected Rectangle ClientRectangle => new Rectangle(Point.Empty, ClientSize);
        protected Keys ModifierKeys { get; private set; }
        protected int Cursor { set { MacWindow.Cursor(value); } }
        protected bool Capture
        {
            get => capture;
            set
            {
                if (value == capture) return;
                capture = value;
                OnMouseCaptureChanged(EventArgs.Empty);
            }
        }

        internal void Run()
        {
            MacWindow.Callback callback = Dispatch;
            MacWindow.Run(Text, ClientSize.Width, ClientSize.Height, MinimumSize.Width, MinimumSize.Height, FrameTimer.Interval, callback);
            GC.KeepAlive(callback);
        }

        int Dispatch(int kind, int a, int b, int c, int d, IntPtr context)
        {
            switch (kind)
            {
                case 1:
                    ClientSize = new Size(a, b);
                    using (var g = new Graphics(context, ClientSize)) OnPaint(new PaintEventArgs(g));
                    break;
                case 2:
                case 3:
                case 4:
                    ModifierKeys = (Keys)d & Keys.Modifiers;
                    var mouse = new MouseEventArgs(new Point(a, b), (MouseButtons)c, d & 255);
                    if (kind == 2) OnMouseMove(mouse);
                    else if (kind == 3) OnMouseDown(mouse);
                    else OnMouseUp(mouse);
                    break;
                case 5: OnMouseLeave(EventArgs.Empty); break;
                case 6:
                    ModifierKeys = (Keys)b;
                    if (a != 0)
                    {
                        var message = new Message { LParam = new IntPtr(c != 0 ? 1 << 30 : 0) };
                        ProcessCmdKey(ref message, (Keys)a | ModifierKeys);
                    }
                    break;
                case 7: OnKeyUp(new KeyEventArgs((Keys)a)); break;
                case 8: OnDeactivate(EventArgs.Empty); break;
                case 9: FrameTimer.Pulse(); break;
                case 10:
                    var closing = new FormClosingEventArgs();
                    OnFormClosing(closing);
                    return closing.Cancel ? 1 : 0;
                case 11: OnShown(EventArgs.Empty); break;
                case 12: OnScroll(new Point(a, b), c / 256f, d / 256f); break;
                case 13: OnWheelZoom(new Point(a, b), c / 256f); break;
            }
            return 0;
        }

        protected void SetStyle(ControlStyles style, bool enabled) { }
        protected void Invalidate() { MacWindow.Invalidate(); }
        protected virtual void OnPaint(PaintEventArgs e) { }
        protected virtual void OnShown(EventArgs e) { }
        protected virtual void OnFormClosing(FormClosingEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseDown(MouseEventArgs e) { }
        protected virtual void OnMouseUp(MouseEventArgs e) { }
        protected virtual void OnScroll(Point location, float deltaX, float deltaY) { }
        protected virtual void OnWheelZoom(Point location, float steps) { }
        protected virtual void OnMouseLeave(EventArgs e) { }
        protected virtual void OnMouseCaptureChanged(EventArgs e) { }
        protected virtual void OnDeactivate(EventArgs e) { }
        protected virtual void OnKeyUp(KeyEventArgs e) { }
        protected virtual bool ProcessCmdKey(ref Message message, Keys keys) => false;
        protected virtual void Dispose(bool disposing) { }
        public void Dispose() { Dispose(true); }
    }

    static class MacWindow
    {
        const string Library = "libQingxiMac.dylib";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Callback(int kind, int a, int b, int c, int d, IntPtr context);
        [DllImport(Library, EntryPoint = "q_run")]
        internal static extern void Run([MarshalAs(UnmanagedType.LPUTF8Str)] string title,
            int width, int height, int minWidth, int minHeight, int interval, Callback callback);
        [DllImport(Library, EntryPoint = "q_screen")] internal static extern void Screen(out int width, out int height);
        [DllImport(Library, EntryPoint = "q_invalidate")] internal static extern void Invalidate();
        [DllImport(Library, EntryPoint = "q_minimized")] internal static extern int IsMinimized();
        [DllImport(Library, EntryPoint = "q_cursor")] internal static extern void Cursor(int value);
        [DllImport(Library, EntryPoint = "q_confirm")]
        internal static extern int Confirm([MarshalAs(UnmanagedType.LPUTF8Str)] string body, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);
    }
}

namespace System.Media
{
    sealed class SoundPlayer : IDisposable
    {
        const string Library = "libQingxiMac.dylib";
        [DllImport(Library)] static extern IntPtr q_sound(byte[] data, int length);
        [DllImport(Library)] static extern void q_play(IntPtr sound);
        [DllImport(Library)] static extern void q_sound_release(IntPtr sound);
        IntPtr sound;

        public SoundPlayer(Stream stream) { Stream = stream; }
        public Stream Stream { get; }

        public void Play()
        {
            if (sound == IntPtr.Zero)
            {
                using var data = new MemoryStream();
                Stream.Position = 0;
                Stream.CopyTo(data);
                byte[] bytes = data.ToArray();
                sound = q_sound(bytes, bytes.Length);
            }
            if (sound != IntPtr.Zero) q_play(sound);
        }

        public void Dispose()
        {
            if (sound != IntPtr.Zero) q_sound_release(sound);
            sound = IntPtr.Zero;
        }
    }
}
