using System;
using Microsoft.Win32;

namespace FotografGoruntuleyici
{
    internal static class Settings
    {
        const string Key = @"Software\FotografGoruntuleyici";
        public static int X, Y, W, H;        // W == 0 -> no saved placement
        public static bool Maximized;
        public static bool ShowInfo = false;
        public static bool Sharpen = false;
        public static int Style = 0;         // 0 = match the OS, 1 = Windows 10, 2 = Windows 11

        static int I(RegistryKey k, string n, int d)
        {
            object v = k.GetValue(n);
            return v is int ? (int)v : d;
        }

        public static void Load()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (k == null) return;
                    X = I(k, "X", 0); Y = I(k, "Y", 0); W = I(k, "W", 0); H = I(k, "H", 0);
                    Maximized = I(k, "Maximized", 0) != 0;
                    ShowInfo = I(k, "ShowInfo", 0) != 0;
                    Sharpen = I(k, "Sharpen", 0) != 0;
                    Style = I(k, "Style", 0);
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue("X", X, RegistryValueKind.DWord);
                    k.SetValue("Y", Y, RegistryValueKind.DWord);
                    k.SetValue("W", W, RegistryValueKind.DWord);
                    k.SetValue("H", H, RegistryValueKind.DWord);
                    k.SetValue("Maximized", Maximized ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ShowInfo", ShowInfo ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Sharpen", Sharpen ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Style", Style, RegistryValueKind.DWord);
                }
            }
            catch { }
        }
    }
}
