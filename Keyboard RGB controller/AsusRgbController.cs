using System;
using System.Management;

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

    public class AsusRgbController
    {
        // Стандартні коди пристроїв для ASUS TUF Gaming (ACPI DEVS)
        private const uint DEVS_KBD_RGB = 0x00100056;
        private const uint DEVS_KBD_BRIGHTNESS = 0x00050021;

        /// <summary>
        /// Встановлює режим, колір та швидкість підсвітки клавіатури
        /// </summary>
        public bool SetRgb(AuraMode mode, byte r, byte g, byte b, AuraSpeed speed = AuraSpeed.Normal)
        {
            // Формуємо пакет параметрів для драйвера ASUS: [режим, R, G, B, швидкість]
            byte[] payload = new byte[]
            {
                (byte)mode,
                r,
                g,
                b,
                (byte)speed
            };

            // Доповнюємо масив до 8 байт для передачі в WMI
            byte[] args = new byte[8];
            Array.Copy(payload, args, payload.Length);

            return InvokeAsusAcpi(DEVS_KBD_RGB, args);
        }

        /// <summary>
        /// Встановлює яскравість клавіатури (від 0 до 3)
        /// </summary>
        public bool SetBrightness(int level)
        {
            level = Math.Clamp(level, 0, 3);
            byte[] args = BitConverter.GetBytes((uint)level);
            return InvokeAsusAcpi(DEVS_KBD_BRIGHTNESS, args);
        }

        private bool InvokeAsusAcpi(uint deviceId, byte[] argBytes)
        {
            try
            {
                // Пошук об'єкта ASUS WMI у просторі імен root\wmi
                using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB");
                foreach (ManagementObject queryObj in searcher.Get())
                {
                    using var inParams = queryObj.GetMethodParameters("DEVS");
                    inParams["Device_ID"] = deviceId;
                    inParams["Control_status"] = argBytes;

                    queryObj.InvokeMethod("DEVS", inParams, null);
                    return true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ACPI Error: {ex.Message}");
            }
            return false;
        }
    }
}