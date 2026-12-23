using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Input
{
    internal sealed class KeyboardActivityHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYUP = 0x0105;

        private readonly LowLevelKeyboardProc _proc;
        private IntPtr _hookId = IntPtr.Zero;

        public KeyboardActivityHook()
        {
            _proc = HookCallback;
            _hookId = SetHook(_proc);

            if (_hookId == IntPtr.Zero)
                Logger.WriteLine("Keyboard activity hook failed");
        }

        public bool IsActive => _hookId != IntPtr.Zero;

        public event Action? KeyDown;

        // Fork: a plain F-row press taken while Fn-Lock is on. repeat is true for auto-repeat while the key is held.
        public event Action<Keys, bool>? FKey;

        // Fork: while Fn-Lock is on the F-row goes through the app. A text field's own F-row is left alone, as without the lock.
        public void GrabFKeys(bool on) => _grabbed = on ? _fRow : [];
        readonly Keys[] _fRow = Enumerable.Range(0, 12).Select(n => (Keys)(Keys.F1 + n)).ToArray();
        Keys[] _grabbed = [];
        readonly HashSet<int> _held = new();

        [StructLayout(LayoutKind.Sequential)]
        struct GuiThreadInfo
        {
            public int cbSize, flags;
            public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
            public int caretLeft, caretTop, caretRight, caretBottom;
        }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

        static bool ModifierHeld() =>
            new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C } // Shift, Ctrl, Alt, LWin, RWin
                .Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0);

        // The control that has keyboard focus (not the top-level window) decides whether we are typing.
        static bool TypingInField()
        {
            var info = new GuiThreadInfo { cbSize = Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(0, ref info) || info.hwndFocus == IntPtr.Zero) return false;
            var name = new System.Text.StringBuilder(64);
            GetClassName(info.hwndFocus, name, 64);
            return name.ToString() is "Edit" or "RichEditD2DPT" or "RichEdit20W";
        }

        private static IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            using Process curProcess = Process.GetCurrentProcess();
            using ProcessModule? curModule = curProcess.MainModule;

            if (curModule is null) return IntPtr.Zero;

            return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vk = Marshal.ReadInt32(lParam);
                bool down = wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN;
                bool up = wParam == (IntPtr)WM_KEYUP || wParam == (IntPtr)WM_SYSKEYUP;

                // Release is checked first, so a key pressed here is always released here, even if focus moved into a text field.
                if (up && _held.Remove(vk)) return (IntPtr)1;

                // Modified combos (Shift/Ctrl/Alt/Win + F-key) are not ours: let them reach Windows and the app untouched.
                if (_grabbed.Contains((Keys)vk) && !TypingInField() && !ModifierHeld())
                {
                    if (down) FKey?.Invoke((Keys)vk, !_held.Add(vk));
                    return (IntPtr)1;
                }

                if (down) KeyDown?.Invoke();
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hookId == IntPtr.Zero) return;

            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
    }
}
