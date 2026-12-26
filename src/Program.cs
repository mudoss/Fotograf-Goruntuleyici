using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FotografGoruntuleyici
{
    internal static class Program
    {
        public const string Version = "1.6.1";

        const string ProgId = "FotografGoruntuleyici.Image";
        const string AppName = "FotografGoruntuleyici";
        const string FriendlyName = "Fotoğraf Görüntüleyici";

        static readonly string[] Exts = new[] { ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".dib", ".gif", ".tif", ".tiff", ".ico", ".webp", ".heic", ".heif", ".avif" };

        static string Skip(string s)
        {
            s = s.TrimStart();
            if (s.Length == 0) return s;
            int i = 0;
            if (s[0] == '"')
            {
                i = 1;
                while (i < s.Length && s[i] != '"') i++;
                i++;
            }
            else
            {
                while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
            }
            return i >= s.Length ? "" : s.Substring(i).TrimStart();
        }

        [STAThread]
        static int Main()
        {
            string[] args = Environment.GetCommandLineArgs();
            // command-line registration hooks used by the installer
            if (args.Length > 1)
            {
                string a = args[1].ToLowerInvariant();
                if (a == "--register") { try { Register(); } catch { } return 0; }
                if (a == "--unregister") { try { Unregister(); } catch { } return 0; }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e) { Crash(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Crash(e.ExceptionObject as Exception); };

            try
            {
                ToolStripManager.Renderer = new DarkRenderer();
                Settings.Load();
                // Start with the sharpening filter off, so it never appears "stuck on" at launch.
                Settings.Sharpen = false;
                Theme.Init(Settings.Style);

                // the shell passes the file as "%1"; everything after the program name is the path
                string rest = Skip(Environment.CommandLine).Trim();
                string path = null;
                if (rest.Length > 0)
                {
                    if (rest[0] == '"')
                    {
                        int j = rest.IndexOf('"', 1);
                        path = j < 0 ? rest.Substring(1) : rest.Substring(1, j - 1);
                    }
                    else path = rest;
                }
                Application.Run(new ViewerForm(path));
                return 0;
            }
            catch (Exception ex)
            {
                Crash(ex);
                return 1;
            }
        }

        static string ExePath { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }

        static void Register()
        {
            string exe = ExePath;
            string cls = @"SOFTWARE\Classes";
            using (var root = Registry.LocalMachine)
            {
                // ProgID
                using (var k = root.CreateSubKey(cls + @"\" + ProgId)) { k.SetValue(null, "Image"); }
                using (var k = root.CreateSubKey(cls + @"\" + ProgId + @"\DefaultIcon")) { k.SetValue(null, "\"" + exe + "\",0"); }
                using (var k = root.CreateSubKey(cls + @"\" + ProgId + @"\shell\open\command")) { k.SetValue(null, "\"" + exe + "\" \"%1\""); }
                // Open with entry
                using (var k = root.CreateSubKey(cls + @"\Applications\" + Path.GetFileName(exe) + @"\shell\open\command")) { k.SetValue(null, "\"" + exe + "\" \"%1\""); }
                using (var k = root.CreateSubKey(cls + @"\Applications\" + Path.GetFileName(exe))) { k.SetValue("FriendlyAppName", FriendlyName); }
                using (var k = root.CreateSubKey(cls + @"\Applications\" + Path.GetFileName(exe) + @"\SupportedTypes")) { }
                // Capabilities
                string capKey = @"SOFTWARE\" + AppName;
                using (var k = root.CreateSubKey(capKey + @"\Capabilities")) { k.SetValue("ApplicationName", FriendlyName); k.SetValue("ApplicationDescription", "Minimal dark image viewer"); }
                using (var k = root.CreateSubKey(capKey + @"\Capabilities\FileAssociations")) { }
                foreach (var e in Exts)
                {
                    using (var k = root.CreateSubKey(cls + @"\Applications\" + Path.GetFileName(exe) + @"\SupportedTypes")) { k.SetValue(e, ""); }
                    using (var k = root.CreateSubKey(capKey + @"\Capabilities\FileAssociations")) { k.SetValue(e, ProgId); }
                    using (var k = Registry.ClassesRoot.CreateSubKey(e + @"\OpenWithProgids")) { k.SetValue(ProgId, new byte[0], RegistryValueKind.None); }
                }
                // RegisteredApplications
                using (var k = root.CreateSubKey(@"SOFTWARE\RegisteredApplications")) { k.SetValue(AppName, @"SOFTWARE\" + AppName + @"\Capabilities"); }
            }
            // notify shell
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            // try to set as default for all claimed types
            try { SetAsDefaultAll(AppName); } catch { }
        }

        static void Unregister()
        {
            string exe = ExePath;
            string exeName = Path.GetFileName(exe);
            using (var root = Registry.LocalMachine)
            {
                foreach (var e in Exts)
                {
                    try
                    {
                        using (var k = Registry.ClassesRoot.OpenSubKey(e + @"\OpenWithProgids", true)) { if (k != null) k.DeleteValue(ProgId, false); }
                    } catch { }
                }
                try { root.DeleteSubKeyTree(@"SOFTWARE\RegisteredApplications\" + AppName, false); } catch { }
                try { root.DeleteSubKeyTree(@"SOFTWARE\Classes\" + ProgId, false); } catch { }
                try { root.DeleteSubKeyTree(@"SOFTWARE\Classes\Applications\" + exeName, false); } catch { }
                try { root.DeleteSubKeyTree(@"SOFTWARE\" + AppName, false); } catch { }
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        // IApplicationAssociationRegistration COM
        [ComImport, Guid("4e530b0a-e611-4c77-a3ac-9031d6b22481"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationAssociationRegistration
        {
            [PreserveSig] int SetAppAsDefault([MarshalAs(UnmanagedType.LPWStr)] string pszAppRegistryName, [MarshalAs(UnmanagedType.LPWStr)] string pszSet, int atSetType);
            [PreserveSig] int SetAppAsDefaultAll([MarshalAs(UnmanagedType.LPWStr)] string pszAppRegistryName);
        }

        static void SetAsDefaultAll(string appName)
        {
            var type = Type.GetTypeFromCLSID(new Guid("591209c7-767b-42b2-9fba-44ee4615f20c"));
            var obj = Activator.CreateInstance(type);
            var reg = (IApplicationAssociationRegistration)obj;
            reg.SetAppAsDefaultAll(appName);
            Marshal.ReleaseComObject(obj);
        }

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        static void Crash(Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FotografGoruntuleyici");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "errors.log"), DateTime.Now.ToString("s") + "  " + ex + "\r\n\r\n");
            }
            catch { }
            try
            {
                MessageBox.Show(L.T("Fotoğraf Görüntüleyici hit an unexpected error:\r\n\r\n") + (ex != null ? ex.Message : "?") +
                                L.T("\r\n\r\nDetails were written to %APPDATA%\\FotografGoruntuleyici\\errors.log"),
                                L.T("Fotoğraf Görüntüleyici"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
