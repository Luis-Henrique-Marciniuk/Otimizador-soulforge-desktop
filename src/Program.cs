using System;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace SoulForgeDesktop
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                ServicePointManager.SecurityProtocol =
                    ServicePointManager.SecurityProtocol | SecurityProtocolType.Tls12;

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnThreadException;
                AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ShowFatalError("Erro ao iniciar o aplicativo", ex);
            }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            ShowFatalError("Erro inesperado na interface", e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            if (ex != null)
            {
                ShowFatalError("Erro fatal não tratado", ex);
            }
            else
            {
                MessageBox.Show(
                    "Ocorreu um erro fatal inesperado: " + Convert.ToString(e.ExceptionObject),
                    "SoulForge Desktop - Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static void ShowFatalError(string title, Exception ex)
        {
            string details = ex != null ? ex.Message : "Erro desconhecido.";
            MessageBox.Show(
                title + ":\r\n\r\n" + details,
                "SoulForge Desktop - Erro",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
