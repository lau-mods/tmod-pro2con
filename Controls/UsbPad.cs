using System;
using System.IO;
using System.Runtime.InteropServices;
using SDL2;
using Terraria.ModLoader;

namespace test.Controls;

[StructLayout(LayoutKind.Sequential)]
internal struct PadSample
{
    public uint Buttons;
    public int X, Y, RX, RY;
}

// Only the SDL device created by this instance is ever detached.
internal sealed class UsbPad : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Start();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(out PadSample state, out int setupEvent);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Stop();
    private readonly Mod mod;
    private IntPtr library, joystick;
    private int instance = -1;
    private Read read;
    private Stop stop;
    private string file;
    private static readonly int[] SdlButtons = { 1, 0, 3, 2, 10, -1, 6, 8, 12, 14, 13, 11, 9, -1, 4, 7, 5, 15, 16, 17, 20 };

    public UsbPad(Mod mod)
    {
        this.mod = mod;
        file = Path.Combine(Path.GetTempPath(), $"terraria-pro2-{Guid.NewGuid():N}.dylib");
        try
        {
            File.WriteAllBytes(file, mod.GetFileBytes("Content/pro2hid.bin"));
            library = NativeLibrary.Load(file);
            File.Delete(file);
            file = null;
            read = Function<Read>("pad_read");
            stop = Function<Stop>("pad_stop");
            if (Function<Start>("pad_start")() == 0) throw new IOException("Could not start USB controller monitoring.");
        }
        catch { Dispose(); throw; }
    }

    private T Function<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));

    // Return false if another controller owns Terraria's primary gamepad slot.
    public bool Poll(out PadSample state, SwitchSettings config, bool inInterface)
    {
        int hasInput = read(out state, out int setupEvent);
        if (setupEvent == 1) mod.Logger.Info("Switch 2 USB initialization complete.");
        else if (setupEvent != 0) mod.Logger.Warn($"Switch 2 USB initialization failed (0x{setupEvent:X8}). Retrying while connected.");
        if (hasInput == 0) { Detach(); return false; }
        int count = SDL.SDL_NumJoysticks();
        for (int i = 0; i < count; ++i)
        {
            if (SDL.SDL_JoystickGetDeviceInstanceID(i) == instance) continue;
            if (SDL.SDL_IsGameController(i) == SDL.SDL_bool.SDL_FALSE) continue;
            bool target = SDL.SDL_JoystickGetDeviceVendor(i) == 0x057e && SDL.SDL_JoystickGetDeviceProduct(i) == 0x2069;
            Detach();
            return target;
        }
        if (joystick == IntPtr.Zero)
        {
            int index = SDL.SDL_JoystickAttachVirtual(1, 6, 21, 0);
            if (index < 0) throw new IOException(SDL.SDL_GetError());
            instance = SDL.SDL_JoystickGetDeviceInstanceID(index);
            joystick = SDL.SDL_JoystickOpen(index);
            if (joystick == IntPtr.Zero) { Detach(); throw new IOException(SDL.SDL_GetError()); }
        }
        for (int i = 0; i < SdlButtons.Length; ++i)
            if (SdlButtons[i] >= 0) SDL.SDL_JoystickSetVirtualButton(joystick, SdlButtons[i], (byte)((state.Buttons >> i) & 1));
        SetStick(0, inInterface ? config.NavigationStick : config.MovementStick,
            inInterface ? config.SecondaryNavigationStick : config.SecondaryMovementStick, state, config);
        SetStick(2, config.AimStick, config.SecondaryAimStick, state, config);
        SDL.SDL_JoystickSetVirtualAxis(joystick, 4, (state.Buttons & (1u << 13)) != 0 ? short.MaxValue : short.MinValue);
        SDL.SDL_JoystickSetVirtualAxis(joystick, 5, (state.Buttons & (1u << 5)) != 0 ? short.MaxValue : short.MinValue);
        SDL.SDL_JoystickUpdate();
        return true;
    }

    private void SetStick(int axis, InputStick primary, InputStick secondary, PadSample state, SwitchSettings config)
    {
        (int, int) Sample(InputStick source) => source switch
        {
            InputStick.Left => (state.X, state.Y),
            InputStick.Right => (state.RX, state.RY),
            _ => (2048, 2048)
        };
        var (x, y) = Sample(primary);
        if (secondary != InputStick.Disabled)
        {
            var (sx, sy) = Sample(secondary);
            static int Distance(int a, int b) => (a - 2048) * (a - 2048) + (b - 2048) * (b - 2048);
            if (Distance(sx, sy) > Distance(x, y)) (x, y) = (sx, sy);
        }
        Axis(axis, x, false, config.StickDeadZonePercent);
        Axis(axis + 1, y, config.InvertUsbVerticalAxis, config.StickDeadZonePercent);
    }

    private void Axis(int index, int sample, bool invert, int deadZone)
    {
        double value = Math.Clamp((sample - 2048) / 2048d, -1, 1);
        double dz = Math.Clamp(deadZone, 0, 60) / 100d;
        value = Math.CopySign(Math.Max(0, Math.Abs(value) - dz) / (1 - dz), value);
        SDL.SDL_JoystickSetVirtualAxis(joystick, index, (short)Math.Round(value * (invert ? -32767 : 32767)));
    }

    public void Detach()
    {
        if (instance < 0) return;
        for (int i = 0; i < SDL.SDL_NumJoysticks(); ++i)
            if (SDL.SDL_JoystickGetDeviceInstanceID(i) == instance) { SDL.SDL_JoystickDetachVirtual(i); break; }
        if (joystick != IntPtr.Zero) SDL.SDL_JoystickClose(joystick);
        joystick = IntPtr.Zero; instance = -1;
    }

    public void Dispose()
    {
        Detach();
        stop?.Invoke();
        if (library != IntPtr.Zero) NativeLibrary.Free(library);
        library = IntPtr.Zero; stop = null;
        if (file != null) File.Delete(file);
    }
}
