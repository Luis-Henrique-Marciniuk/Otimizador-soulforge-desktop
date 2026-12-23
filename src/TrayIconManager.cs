using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoulForgeDesktop
{
    public enum TrayState
    {
        Running,
        PendingApproval,
        Assistant,
        Paused,
        SafetyStop,
        UpdateAvailable
    }

    public sealed class TrayIconManager : IDisposable
    {
        private const int MaxTooltipLength = 63;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private Icon _currentIcon;
        private IntPtr _currentIconHandle;
        private TrayState _state;
        private bool _disposed;

        public TrayIconManager(
            Action onShowWindow,
            Action onReload,
            Action onCheckUpdate,
            Action onOpenFolder,
            Action onExit)
        {
            _menu = new ContextMenuStrip();

            ToolStripMenuItem showItem = new ToolStripMenuItem("Mostrar janela");
            showItem.Click += delegate { if (onShowWindow != null) onShowWindow(); };

            ToolStripMenuItem reloadItem = new ToolStripMenuItem("Recarregar jogo + script");
            reloadItem.Click += delegate { if (onReload != null) onReload(); };

            ToolStripMenuItem updateItem = new ToolStripMenuItem("Verificar atualização");
            updateItem.Click += delegate { if (onCheckUpdate != null) onCheckUpdate(); };

            ToolStripMenuItem openFolderItem = new ToolStripMenuItem("Abrir pasta");
            openFolderItem.Click += delegate { if (onOpenFolder != null) onOpenFolder(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Sair");
            exitItem.Click += delegate { if (onExit != null) onExit(); };

            _menu.Items.Add(showItem);
            _menu.Items.Add(reloadItem);
            _menu.Items.Add(updateItem);
            _menu.Items.Add(openFolderItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.Visible = true;

            _notifyIcon.DoubleClick += delegate { if (onShowWindow != null) onShowWindow(); };
            _notifyIcon.BalloonTipClicked += delegate { if (onShowWindow != null) onShowWindow(); };
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && onShowWindow != null)
                {
                    onShowWindow();
                }
            };

            _state = TrayState.Paused;
            SetState(TrayState.Paused, "SoulForge Desktop - Iniciando");
        }

        public TrayState CurrentState
        {
            get { return _state; }
        }

        public void SetState(TrayState state, string tooltip)
        {
            if (_disposed)
            {
                return;
            }

            _state = state;
            ApplyIconForState(state);
            _notifyIcon.Text = TruncateTooltip(tooltip);
        }

        public void ShowBalloon(string title, string message, ToolTipIcon icon)
        {
            if (_disposed)
            {
                return;
            }

            string safeTitle = string.IsNullOrEmpty(title) ? "SoulForge Desktop" : title;
            string safeMessage = string.IsNullOrEmpty(message) ? string.Empty : message;
            if (safeMessage.Length > 250)
            {
                safeMessage = safeMessage.Substring(0, 247) + "...";
            }

            _notifyIcon.ShowBalloonTip(5000, safeTitle, safeMessage, icon);
        }

        private void ApplyIconForState(TrayState state)
        {
            Color badgeColor;
            string glyph = string.Empty;

            switch (state)
            {
                case TrayState.Running:
                    badgeColor = Color.FromArgb(79, 214, 122);
                    break;
                case TrayState.PendingApproval:
                    badgeColor = Color.FromArgb(245, 185, 66);
                    glyph = "!";
                    break;
                case TrayState.Assistant:
                    badgeColor = Color.FromArgb(79, 195, 247);
                    glyph = "A";
                    break;
                case TrayState.SafetyStop:
                    badgeColor = Color.FromArgb(224, 82, 79);
                    glyph = "!";
                    break;
                case TrayState.UpdateAvailable:
                    badgeColor = Color.FromArgb(186, 122, 255);
                    glyph = "^";
                    break;
                default:
                    badgeColor = Color.FromArgb(150, 150, 165);
                    break;
            }

            Bitmap bmp = new Bitmap(16, 16);
            IntPtr newHandle = IntPtr.Zero;
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(28, 22, 42)))
                    {
                        g.FillEllipse(bg, 0, 0, 15, 15);
                    }

                    using (Pen border = new Pen(badgeColor, 1.5f))
                    {
                        g.DrawEllipse(border, 1, 1, 13, 13);
                    }

                    if (string.IsNullOrEmpty(glyph))
                    {
                        using (SolidBrush dot = new SolidBrush(badgeColor))
                        {
                            g.FillEllipse(dot, 4, 4, 7, 7);
                        }
                    }
                    else
                    {
                        using (Font font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush textBrush = new SolidBrush(badgeColor))
                        {
                            StringFormat sf = new StringFormat();
                            sf.Alignment = StringAlignment.Center;
                            sf.LineAlignment = StringAlignment.Center;
                            g.DrawString(glyph, font, textBrush, new RectangleF(0, 0, 16, 16), sf);
                        }
                    }
                }

                newHandle = bmp.GetHicon();
                Icon newIcon = Icon.FromHandle(newHandle);

                Icon oldIcon = _currentIcon;
                IntPtr oldHandle = _currentIconHandle;

                _notifyIcon.Icon = newIcon;
                _currentIcon = newIcon;
                _currentIconHandle = newHandle;
                newHandle = IntPtr.Zero;

                if (oldIcon != null)
                {
                    oldIcon.Dispose();
                }
                if (oldHandle != IntPtr.Zero)
                {
                    DestroyIcon(oldHandle);
                }
            }
            finally
            {
                if (newHandle != IntPtr.Zero)
                {
                    DestroyIcon(newHandle);
                }
                bmp.Dispose();
            }
        }

        private static string TruncateTooltip(string text)
        {
            string value = string.IsNullOrEmpty(text) ? "SoulForge Desktop" : text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (value.Length > MaxTooltipLength)
            {
                return value.Substring(0, MaxTooltipLength - 3) + "...";
            }
            return value;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            _notifyIcon.Visible = false;
            _notifyIcon.Icon = null;

            if (_currentIcon != null)
            {
                _currentIcon.Dispose();
                _currentIcon = null;
            }
            if (_currentIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_currentIconHandle);
                _currentIconHandle = IntPtr.Zero;
            }

            _notifyIcon.Dispose();
            _menu.Dispose();
        }
    }
}
