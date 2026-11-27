using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TufRgbControl
{
    public enum AuraMode : byte
    {
        Static = 0,
        Breathing = 1,
        ColorCycle = 2,
        Strobe = 10
    }

    public enum AuraSpeed : byte
    {
        Slow = 0xE1,
        Normal = 0xEB,
        Fast = 0xF5
    }

    /// <summary>
    /// Керування підсвіткою клавіатури ASUS TUF через драйвер ATKACPI (той самий шлях, що й в Armoury Crate / G-Helper).
    /// </summary>
    public sealed class AsusRgbController : IDisposable
    {
        private const uint DEVS = 0x53564544;               // "DEVS" - метод запису стану пристрою
        private const uint DEVID_TUF_KB_BRIGHTNESS = 0x00050021;
        private const uint DEVID_TUF_KB_RGB = 0x00100056;
        private const uint IOCTL_ATKACPI = 0x0022240C;

        private readonly object _lock = new();
        private SafeFileHandle? _handle;

        /// <summary>Текст останньої помилки (для відображення в інтерфейсі).</summary>
        public string LastError { get; private set; } = "";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition,
            uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice, uint dwIoControlCode,
            byte[] lpInBuffer, uint nInBufferSize,
            byte[] lpOutBuffer, uint nOutBufferSize,
            out uint lpBytesReturned, IntPtr lpOverlapped);

        /// <summary>Встановлює режим, колір та швидкість підсвітки.</summary>
        public bool SetRgb(AuraMode mode, byte r, byte g, byte b, AuraSpeed speed = AuraSpeed.Normal)
        {
            // Формат пакета TUF RGB: [cmd, режим, R, G, B, швидкість]
            // cmd = 0 -> застосувати без збереження у пам'ять клавіатури
            byte[] payload = { 0, (byte)mode, r, g, b, (byte)speed };
            return DeviceSet(DEVID_TUF_KB_RGB, payload);
        }

        /// <summary>Встановлює яскравість клавіатури (0-3).</summary>
        public bool SetBrightness(int level)
        {
            level = Math.Clamp(level, 0, 3);
            // 0x80 - прапорець "застосувати", без нього драйвер значення ігнорує
            byte[] payload = BitConverter.GetBytes((uint)(0x80 | level));
            return DeviceSet(DEVID_TUF_KB_BRIGHTNESS, payload);
        }

        private bool DeviceSet(uint deviceId, byte[] parameters)
        {
            lock (_lock)
            {
                try
                {
                    if (!EnsureOpen()) return false;

                    // args = [DeviceID (4 байти)][parameters]
                    byte[] args = new byte[4 + parameters.Length];
                    BitConverter.GetBytes(deviceId).CopyTo(args, 0);
                    parameters.CopyTo(args, 4);

                    // acpiBuf = [DEVS (4)][довжина args (4)][args]
                    byte[] acpiBuf = new byte[8 + args.Length];
                    BitConverter.GetBytes(DEVS).CopyTo(acpiBuf, 0);
                    BitConverter.GetBytes((uint)args.Length).CopyTo(acpiBuf, 4);
                    args.CopyTo(acpiBuf, 8);

                    byte[] outBuf = new byte[16];
                    if (!DeviceIoControl(_handle!, IOCTL_ATKACPI, acpiBuf, (uint)acpiBuf.Length,
                                         outBuf, (uint)outBuf.Length, out _, IntPtr.Zero))
                    {
                        LastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                        CloseHandle();
                        return false;
                    }

                    int result = BitConverter.ToInt32(outBuf, 0);
                    if (result != 1)
                    {
                        LastError = $"ACPI повернув код {result}";
                        return false;
                    }

                    LastError = "";
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    CloseHandle();
                    return false;
                }
            }
        }

        private bool EnsureOpen()
        {
            if (_handle is { IsInvalid: false, IsClosed: false }) return true;

            // GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, OPEN_EXISTING
            var h = CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h.IsInvalid)
            {
                LastError = "Не вдалося відкрити драйвер ATKACPI: " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                h.Dispose();
                return false;
            }

            _handle = h;
            return true;
        }

        private void CloseHandle()
        {
            _handle?.Dispose();
            _handle = null;
        }

        public void Dispose()
        {
            lock (_lock) CloseHandle();
        }
    }
}
