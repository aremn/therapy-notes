using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace AudioRecorderTrayApp.Services
{
    public sealed class GlobalHotkey : IDisposable
    {
        private const int Id = 9000;
        private const int WmHotkey = 0x0312;
        private readonly IntPtr _window;
        private readonly HwndSource _source;
        private readonly Action _pressed;

        public GlobalHotkey(IntPtr window, Action pressed)
        {
            _window = window;
            _pressed = pressed;
            _source = HwndSource.FromHwnd(window);
            _source.AddHook(OnMessage);
        }

        /// <summary>Returns false if another program already uses this combination.</summary>
        public bool Set(HotkeySettings hotkey)
        {
            UnregisterHotKey(_window, Id);
            return RegisterHotKey(_window, Id, (uint)hotkey.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key));
        }

        public void Dispose()
        {
            _source.RemoveHook(OnMessage);
            UnregisterHotKey(_window, Id);
        }

        private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmHotkey && wParam.ToInt32() == Id)
            {
                handled = true;
                _pressed();
            }

            return IntPtr.Zero;
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
