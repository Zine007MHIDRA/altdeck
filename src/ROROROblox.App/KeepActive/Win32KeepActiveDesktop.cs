// Adapted from Ur AFK by 626 Labs LLC, commit c3b57dd (Apache 2.0; see THIRD-PARTY-NOTICES.txt). Changed for AltDeck.
// Copyright 2026 626Labs LLC. Licensed under the Apache License, Version 2.0 (LICENSE-APACHE-2.0.txt).
// Changed for AltDeck: focus, key press and restore are one step; a minimized window is minimized again;
// added the check for a busy person.
using System.Diagnostics;
using System.Runtime.InteropServices;
using ROROROblox.Core.Diagnostics;

namespace ROROROblox.App.KeepActive;

/// <summary>
/// The only place in AltDeck that presses a key, and the only key is Space. It is pressed as a keyboard
/// would press it: nothing is sent into Roblox's process.
/// </summary>
internal sealed class Win32KeepActiveDesktop : IKeepActiveDesktop
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);

    private const ushort VkSpace = 0x20;
    private const uint KeyUp = 0x0002;
    private const uint InputKeyboard = 1;
    private const int SwRestore = 9;
    private const int SwShowMinNoActive = 7;
    private const uint SpiGetForegroundLockTimeout = 0x2000;
    private const uint SpiSetForegroundLockTimeout = 0x2001;
    private const uint SpifSendChange = 0x02;

    public bool IsPersonBusy()
    {
        // 1 locked or away, 2 full-screen program, 3 full-screen game, 4 presenting. Unknown counts as busy.
        if (SHQueryUserNotificationState(out var state) != 0 || state is >= 1 and <= 4)
        {
            return true;
        }

        var last = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref last) || unchecked((uint)Environment.TickCount - last.Tick) < Quiet.TotalMilliseconds)
        {
            return true;
        }

        for (var key = 1; key < 255; key++)
        {
            if (GetAsyncKeyState(key) < 0)
            {
                return true; // held down, so there is no new input to see
            }
        }

        return false;
    }

    public TapResult Tap(int pid)
    {
        var before = GetForegroundWindow();
        nint window;
        try
        {
            using var process = Process.GetProcessById(pid);
            window = process.MainWindowHandle;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return TapResult.WrongWindow;
        }

        if (window == 0)
        {
            return TapResult.WrongWindow;
        }

        var wasMinimized = IsIconic(window);
        try
        {
            BringToFront(window, wasMinimized);
            Thread.Sleep(250);

            // Never press a key unless the account's own window is in front at this moment.
            GetWindowThreadProcessId(GetForegroundWindow(), out var inFront);
            if (inFront != pid)
            {
                return TapResult.WrongWindow;
            }

            var down = Send(0);
            Thread.Sleep(50);
            var up = Send(KeyUp);
            Thread.Sleep(50);
            return down && up ? TapResult.Tapped : TapResult.Refused;
        }
        finally
        {
            if (before != 0 && before != window)
            {
                SetForegroundWindow(before);
            }

            if (wasMinimized)
            {
                ShowWindow(window, SwShowMinNoActive);
            }
        }
    }

    /// <summary>
    /// Windows refuses to change the front window for a program in the background. Joining the front
    /// window's input and lifting the wait for a moment is what makes it work; both are undone here.
    /// </summary>
    private static void BringToFront(nint window, bool minimized)
    {
        if (minimized)
        {
            ShowWindow(window, SwRestore);
        }

        var front = GetForegroundWindow();
        var theirs = front != 0 ? GetWindowThreadProcessId(front, out _) : 0;
        var ours = GetCurrentThreadId();
        var joined = theirs != 0 && theirs != ours && AttachThreadInput(theirs, ours, true);
        uint wait = 0;
        var lifted = false;
        try
        {
            lifted = SystemParametersInfoGet(SpiGetForegroundLockTimeout, 0, ref wait, 0)
                && SystemParametersInfoSet(SpiSetForegroundLockTimeout, 0, 0, SpifSendChange);
            SetForegroundWindow(window);
            BringWindowToTop(window);
        }
        finally
        {
            if (lifted)
            {
                SystemParametersInfoSet(SpiSetForegroundLockTimeout, 0, (nint)wait, SpifSendChange);
            }

            if (joined)
            {
                AttachThreadInput(theirs, ours, false);
            }
        }
    }

    private static bool Send(uint flags)
    {
        Input[] input = [new Input
        {
            Type = InputKeyboard,
            Keyboard = new KeyboardInput { Key = VkSpace, Scan = (ushort)MapVirtualKeyW(VkSpace, 0), Flags = flags },
        }];
        return SendInput(1, input, InputSize) == 1;
    }

    /// <summary>Windows rejects the call unless this is exactly 40 on a 64-bit PC.</summary>
    internal static int InputSize => Marshal.SizeOf<Input>();

    // Laid out as Windows' INPUT on 64-bit: the keyboard part starts at 8, and the union is as long as its
    // mouse part, which makes 40 bytes.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public nint Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Tick;
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint type);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int pid);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint from, uint to, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoGet(uint action, uint param, ref uint value, uint flags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoSet(uint action, uint param, nint value, uint flags);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
