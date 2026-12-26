using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BananaBotterInstaller
{
    public sealed class InstallerForm : Form
    {
        private static readonly Color BgDark = Color.FromArgb(18, 18, 22);
        private static readonly Color CardBg = Color.FromArgb(27, 27, 34);
        private static readonly Color BorderCol = Color.FromArgb(56, 56, 66);
        private static readonly Color TextPrimary = Color.FromArgb(244, 243, 248);
        private static readonly Color TextMuted = Color.FromArgb(170, 170, 182);
        private static readonly Color BananaGold = Color.FromArgb(255, 223, 51);
        private static readonly Color OkGreen = Color.FromArgb(94, 232, 141);
        private static readonly Color WarnAmber = Color.FromArgb(255, 196, 64);

        private readonly TextBox txtGtDir;
        private readonly Label lblGtStatus;
        private readonly TextBox txtDownloadsDir;
        private readonly CheckBox chkPlugin;
        private readonly CheckBox chkBepInEx;
        private readonly CheckBox chkEngine;
        private readonly CheckBox chkDeps;
        private readonly Label lblDepsStatus;
        private readonly CheckBox chkShortcut;
        private readonly CheckBox chkLaunchAfter;
        private readonly Button btnInstall;
        private readonly Button btnOpenPlugins;
        private readonly Button btnOpenDownloads;
        private readonly Button btnRemovePlugin;
        private readonly ProgressBar progressBar;
        private readonly TextBox txtLog;
        private bool isBusy;

        public InstallerForm()
        {
            Text = "Banana Botter Quick Installer";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(660, 560);
            BackColor = BgDark;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            var lblTitle = new Label
            {
                Text = "Banana Botter Quick Installer",
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = BananaGold,
                Location = new Point(20, 14),
                AutoSize = true
            };
            Controls.Add(lblTitle);

            var lblSub = new Label
            {
                Text = "Banana Botter Menu Plugin + BepInEx 5 (x64) + BotEngine Setup",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                ForeColor = TextMuted,
                Location = new Point(22, 46),
                AutoSize = true
            };
            Controls.Add(lblSub);

            // Card 1: Gorilla Tag Directory
            var cardGt = MakeCard(20, 76, 620, 86);
            cardGt.Controls.Add(new Label
            {
                Text = "Gorilla Tag Directory",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(12, 8),
                AutoSize = true
            });

            txtGtDir = MakeTextBox(12, 32, 408);
            txtGtDir.TextChanged += (_, __) => RefreshStatusLabels();
            cardGt.Controls.Add(txtGtDir);

            var btnBrowseGt = MakeSecondaryButton("Browse...", 428, 30, 84);
            btnBrowseGt.Click += (_, __) => BrowseFolder(txtGtDir, "Select your Gorilla Tag folder");
            cardGt.Controls.Add(btnBrowseGt);

            var btnAutoDetect = MakeSecondaryButton("Auto-Detect", 518, 30, 90);
            btnAutoDetect.Click += (_, __) => RunAutoDetect();
            cardGt.Controls.Add(btnAutoDetect);

            lblGtStatus = new Label
            {
                Text = "Scanning...",
                Location = new Point(12, 61),
                Size = new Size(596, 18),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular)
            };
            cardGt.Controls.Add(lblGtStatus);
            Controls.Add(cardGt);

            // Card 2: Downloads Target
            var cardDl = MakeCard(20, 170, 620, 68);
            cardDl.Controls.Add(new Label
            {
                Text = "BotEngine Downloads Folder",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(12, 8),
                AutoSize = true
            });

            txtDownloadsDir = MakeTextBox(12, 32, 500);
            txtDownloadsDir.Text = InstallerCore.GetDefaultDownloadsTarget();
            cardDl.Controls.Add(txtDownloadsDir);

            var btnBrowseDl = MakeSecondaryButton("Browse...", 518, 30, 90);
            btnBrowseDl.Click += (_, __) => BrowseFolder(txtDownloadsDir, "Select folder for BotEngine.exe");
            cardDl.Controls.Add(btnBrowseDl);
            Controls.Add(cardDl);

            // Card 3: Install Options
            var cardOpts = MakeCard(20, 246, 620, 118);
            cardOpts.Controls.Add(new Label
            {
                Text = "Install Options",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                Location = new Point(12, 8),
                AutoSize = true
            });

            chkPlugin = MakeCheck("Install / Update Banana_Botter_Menu.dll to BepInEx\\plugins", 14, 30, true);
            chkBepInEx = MakeCheck("Install official BepInEx 5 (x64) if missing", 14, 52, true);
            chkEngine = MakeCheck("Copy BotEngine.exe to Downloads folder", 14, 74, true);
            chkDeps = MakeCheck("Check & install missing runtimes (VC++ x64 / .NET 8)", 14, 96, true);

            chkShortcut = MakeCheck("Create Desktop shortcut", 390, 30, true);
            chkLaunchAfter = MakeCheck("Launch BotEngine after install", 390, 52, false);

            var btnDiag = MakeSecondaryButton("Export Bug Report ZIP", 390, 72, 210);
            btnDiag.Size = new Size(210, 23);
            btnDiag.Font = new Font("Segoe UI", 8.2f, FontStyle.Regular);
            btnDiag.Click += (_, __) =>
            {
                try
                {
                    string zp = InstallerCore.ExportDiagnosticsZip(txtGtDir.Text);
                    AppendLog($"Exported sanitized diagnostics: {zp}");
                }
                catch (Exception ex)
                {
                    AppendLog($"Diagnostics export failed: {ex.Message}");
                }
            };

            lblDepsStatus = new Label
            {
                Text = "",
                Location = new Point(390, 97),
                Size = new Size(218, 18),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Regular)
            };

            cardOpts.Controls.AddRange(new Control[]
            {
                chkPlugin, chkBepInEx, chkEngine, chkDeps, chkShortcut, chkLaunchAfter, btnDiag, lblDepsStatus
            });
            Controls.Add(cardOpts);

            // Action Buttons
            btnInstall = new Button
            {
                Text = "Install Now",
                Location = new Point(20, 374),
                Size = new Size(190, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = BananaGold,
                ForeColor = Color.FromArgb(18, 18, 22),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += async (_, __) => await StartInstallAsync();
            Controls.Add(btnInstall);

            btnOpenPlugins = MakeSecondaryButton("Open Plugins", 220, 376, 132);
            btnOpenPlugins.Size = new Size(132, 32);
            btnOpenPlugins.Click += (_, __) => OpenDirectory(Path.Combine(txtGtDir.Text, "BepInEx", "plugins"));
            Controls.Add(btnOpenPlugins);

            btnOpenDownloads = MakeSecondaryButton("Open Downloads", 360, 376, 136);
            btnOpenDownloads.Size = new Size(136, 32);
            btnOpenDownloads.Click += (_, __) => OpenDirectory(txtDownloadsDir.Text);
            Controls.Add(btnOpenDownloads);

            btnRemovePlugin = MakeSecondaryButton("Remove Plugin", 504, 376, 136);
            btnRemovePlugin.Size = new Size(136, 32);
            btnRemovePlugin.Click += (_, __) => RemovePlugin();
            Controls.Add(btnRemovePlugin);

            progressBar = new ProgressBar
            {
                Location = new Point(20, 418),
                Size = new Size(620, 14),
                Minimum = 0,
                Maximum = 100,
                Value = 0
            };
            Controls.Add(progressBar);

            txtLog = new TextBox
            {
                Location = new Point(20, 440),
                Size = new Size(620, 104),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(14, 14, 18),
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.5f, FontStyle.Regular)
            };
            Controls.Add(txtLog);

            Shown += (_, __) =>
            {
                AppendLog("Banana Botter Quick Installer ready.");
                RunAutoDetect();
                RefreshStatusLabels();
            };
        }

        private Panel MakeCard(int x, int y, int w, int h)
        {
            var p = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = CardBg
            };
            p.Paint += (_, e) =>
            {
                using var pen = new Pen(BorderCol, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            };
            return p;
        }

        private TextBox MakeTextBox(int x, int y, int w)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(w, 24),
                BackColor = Color.FromArgb(14, 14, 18),
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private Button MakeSecondaryButton(string text, int x, int y, int w)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(38, 38, 48),
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = BorderCol;
            return btn;
        }

        private CheckBox MakeCheck(string text, int x, int y, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Checked = isChecked,
                ForeColor = TextPrimary,
                BackColor = CardBg
            };
        }

        private void RunAutoDetect()
        {
            string found = InstallerCore.DetectGorillaTagDirectory();
            if (!string.IsNullOrEmpty(found))
            {
                txtGtDir.Text = found;
                AppendLog($"Detected Gorilla Tag: {found}");
            }
            else
            {
                AppendLog("Could not auto-detect Gorilla Tag. Click Browse... to select your folder.");
            }
            RefreshStatusLabels();
        }

        private void RefreshStatusLabels()
        {
            string dir = txtGtDir.Text.Trim();
            if (!InstallerCore.IsValidGorillaTagDir(dir))
            {
                lblGtStatus.Text = "Gorilla Tag.exe not found in selected folder.";
                lblGtStatus.ForeColor = WarnAmber;
            }
            else
            {
                var st = InstallerCore.CheckBepInExStatus(dir);
                if (st.Installed)
                {
                    lblGtStatus.Text = $"Found Gorilla Tag | {st.Details}";
                    lblGtStatus.ForeColor = OkGreen;
                }
                else
                {
                    lblGtStatus.Text = $"Found Gorilla Tag | {st.Details} - will install automatically";
                    lblGtStatus.ForeColor = WarnAmber;
                }
            }

            bool vcOk = InstallerCore.CheckVcRedistX64();
            bool netOk = InstallerCore.CheckDotNet8Desktop();
            lblDepsStatus.Text = $"VC++ x64: {(vcOk ? "OK" : "Missing")} | .NET 8: {(netOk ? "OK" : "Opt")}";
            lblDepsStatus.ForeColor = vcOk ? OkGreen : WarnAmber;
        }

        private void BrowseFolder(TextBox target, string desc)
        {
            using var dlg = new FolderBrowserDialog { Description = desc, UseDescriptionForTitle = true };
            if (Directory.Exists(target.Text)) dlg.SelectedPath = target.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                target.Text = dlg.SelectedPath;
        }

        private void OpenDirectory(string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                {
                    AppendLog($"Folder does not exist yet: {dir}");
                    return;
                }
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppendLog($"Failed to open folder: {ex.Message}");
            }
        }

        private void RemovePlugin()
        {
            if (isBusy) return;
            string dir = txtGtDir.Text.Trim();
            string pluginPath = Path.Combine(dir, "BepInEx", "plugins", InstallerCore.PluginFileName);
            if (!File.Exists(pluginPath))
            {
                AppendLog("Banana_Botter_Menu.dll is not currently installed in BepInEx\\plugins.");
                return;
            }
            try
            {
                File.Delete(pluginPath);
                AppendLog($"Removed {pluginPath}");
            }
            catch (Exception ex)
            {
                AppendLog($"Failed to remove plugin (close Gorilla Tag first): {ex.Message}");
            }
        }

        private async Task StartInstallAsync()
        {
            if (isBusy) return;
            SetBusy(true);
            progressBar.Value = 0;

            var opts = new InstallOptions
            {
                GorillaTagDir = txtGtDir.Text.Trim(),
                DownloadsTargetDir = txtDownloadsDir.Text.Trim(),
                InstallPlugin = chkPlugin.Checked,
                InstallBepInExIfMissing = chkBepInEx.Checked,
                ExtractBotEngine = chkEngine.Checked,
                InstallDependencies = chkDeps.Checked,
                CreateShortcut = chkShortcut.Checked,
                LaunchBotEngineAfter = chkLaunchAfter.Checked
            };

            try
            {
                await Task.Run(() => InstallerCore.RunInstallAsync(
                    opts,
                    msg => SafeUi(() => AppendLog(msg)),
                    pct => SafeUi(() => progressBar.Value = Math.Clamp(pct, 0, 100)))).ConfigureAwait(true);

                RefreshStatusLabels();
                MessageBox.Show(this, "Banana Botter installation finished!", "Install Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog($"ERROR: {ex.Message}");
                MessageBox.Show(this, ex.Message, "Install Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            btnInstall.Enabled = !busy;
            btnInstall.Text = busy ? "Installing..." : "Install Now";
            btnRemovePlugin.Enabled = !busy;
        }

        private void SafeUi(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
                BeginInvoke(action);
            else
                action();
        }

        private void AppendLog(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}";
            txtLog.AppendText(line);
        }
    }
}
