using System;
using System.IO;
using System.Windows.Forms;

namespace DvdPlayer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string vlcDir = Path.Combine(baseDir, "vlc");

            if (!File.Exists(Path.Combine(vlcDir, "libvlc.dll")))
            {
                MessageBox.Show(
                    "libvlc.dll が見つかりません。\n\n" +
                    "同梱の setup-vlc.ps1 を実行して VLC ランタイムを取得してから\n" +
                    "起動してください。\n\n場所: " + vlcDir,
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            NativeMethods.SetDllDirectoryW(vlcDir);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MainForm form = new MainForm();

            // コマンドライン引数やドロップで渡されたパスがあれば即再生する。
            if (args != null && args.Length > 0 && File.Exists(args[0]))
            {
                form.InitialPlayPath = args[0];
            }

            Application.Run(form);
        }
    }
}
