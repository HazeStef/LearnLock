using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LearnLock;

/// <summary>
/// Swallows the shortcuts that would leave the lesson: the Windows key, Alt+Tab, Alt+Esc, Ctrl+Esc,
/// Ctrl+Shift+Esc (Task Manager), Alt+F4 and Alt+Space. Ctrl+Alt+Del cannot be blocked by any program;
/// that is by design in Windows, and why the scheduled task restarts LearnLock every minute.
///
/// It also catches the hidden parent shortcut, Ctrl+Alt+G (AltGr+G on a Danish keyboard is the same
/// keys), which opens the PIN box. It has to be caught here: while the YouTube player has the focus,
/// key presses go to YouTube's frame and never reach our page.
/// </summary>
internal sealed class KeyboardBlocker : IDisposable
{
	private const int WH_KEYBOARD_LL = 13;
	private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
	private const int LLKHF_ALTDOWN = 0x20;
	private const int VK_TAB = 0x09, VK_ESCAPE = 0x1B, VK_SPACE = 0x20, VK_F4 = 0x73, VK_G = 0x47;
	private const int VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_APPS = 0x5D, VK_CONTROL = 0x11;

	private readonly LowLevelKeyboardProc _callback;
	private readonly bool _blockShortcuts;
	private readonly Func<bool> _isOurWindowActive;
	private readonly Action _onParentShortcut;
	private IntPtr _hook;

	/// <param name="blockShortcuts">False in --demo: only the parent shortcut is caught.</param>
	/// <param name="isOurWindowActive">The parent shortcut only counts while LearnLock is the active window.</param>
	/// <param name="onParentShortcut">Called on the UI thread; must return quickly (Windows drops slow hooks).</param>
	public KeyboardBlocker(bool blockShortcuts, Func<bool> isOurWindowActive, Action onParentShortcut)
	{
		_blockShortcuts = blockShortcuts;
		_isOurWindowActive = isOurWindowActive;
		_onParentShortcut = onParentShortcut;

		// The delegate must stay referenced for as long as the hook is installed.
		_callback = OnKey;
		_hook = SetWindowsHookEx(WH_KEYBOARD_LL, _callback, GetModuleHandle(null), 0);
	}

	public bool Installed => _hook != IntPtr.Zero;

	public void Dispose()
	{
		if (_hook != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_hook);
			_hook = IntPtr.Zero;
		}
	}

	private IntPtr OnKey(int code, IntPtr message, IntPtr data)
	{
		if (code >= 0)
		{
			var key = Marshal.PtrToStructure<KbdLlHookStruct>(data);
			bool alt = (key.Flags & LLKHF_ALTDOWN) != 0;
			bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
			bool down = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
			if (key.VkCode == VK_G && alt && ctrl && _isOurWindowActive())
			{
				if (down)
				{
					_onParentShortcut();
				}

				return 1;
			}

			if (_blockShortcuts && ShouldBlock(key.VkCode, alt, ctrl))
			{
				return 1;
			}
		}

		return CallNextHookEx(_hook, code, message, data);
	}

	private static bool ShouldBlock(int vk, bool alt, bool ctrl) => vk switch
	{
		VK_LWIN or VK_RWIN or VK_APPS => true,
		VK_TAB or VK_F4 or VK_SPACE => alt,
		VK_ESCAPE => alt || ctrl,
		_ => false,
	};

	private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr message, IntPtr data);

	[StructLayout(LayoutKind.Sequential)]
	private struct KbdLlHookStruct
	{
		public int VkCode;
		public int ScanCode;
		public int Flags;
		public int Time;
		public IntPtr ExtraInfo;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnhookWindowsHookEx(IntPtr hook);

	[DllImport("user32.dll")]
	private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr GetModuleHandle(string? name);
}

/// <summary>
/// Identifies this Windows sign-in, so the every-minute relaunch knows the child already passed today's
/// lesson in this sign-in. Uses the sign-in time Windows records for the session.
/// </summary>
internal static class SessionKey
{
	private const int WTSSessionInfo = 24;
	private static readonly IntPtr CurrentServer = IntPtr.Zero;
	private const int CurrentSession = -1;

	public static string Get()
	{
		try
		{
			if (WTSQuerySessionInformation(CurrentServer, CurrentSession, WTSSessionInfo, out IntPtr buffer, out int _))
			{
				try
				{
					var info = Marshal.PtrToStructure<WtsInfo>(buffer);
					if (info.LogonTime > 0)
					{
						return $"wts:{info.SessionId}:{info.LogonTime}";
					}
				}
				finally
				{
					WTSFreeMemory(buffer);
				}
			}
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
		}

		// Fallback: boot time (to 10 minutes) and session number. Good enough to tell sign-ins apart.
		long bootTenMinutes = DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64).Ticks / (TimeSpan.TicksPerMinute * 10);
		return $"boot:{bootTenMinutes}:{Process.GetCurrentProcess().SessionId}";
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WtsInfo
	{
		public int State;
		public int SessionId;
		public int IncomingBytes;
		public int OutgoingBytes;
		public int IncomingFrames;
		public int OutgoingFrames;
		public int IncomingCompressedBytes;
		public int OutgoingCompressedBytes;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string WinStationName;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)]
		public string Domain;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)]
		public string UserName;
		public long ConnectTime;
		public long DisconnectTime;
		public long LastInputTime;
		public long LogonTime;
		public long CurrentTime;
	}

	[DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "WTSQuerySessionInformationW")]
	private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

	[DllImport("wtsapi32.dll")]
	private static extern void WTSFreeMemory(IntPtr memory);
}

internal static class WindowOrder
{
	private static readonly IntPtr HwndTopmost = new(-1);
	private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010;

	/// <summary>Puts the window back at the top of the always-on-top windows, above e.g. Task Manager set to stay on top.</summary>
	public static void Raise(IntPtr window) =>
		SetWindowPos(window, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

	/// <summary>True when the window (or one of LearnLock's screen covers) is the one the keyboard goes to.</summary>
	public static bool IsForeground(IEnumerable<IntPtr> windows) => windows.Contains(GetForegroundWindow());

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
