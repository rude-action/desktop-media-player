using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DvdPlayer
{
    /// <summary>
    /// メインウィンドウ。メニューバー・映像表示エリア・下部コントロールバーで構成される。
    /// 映像そのものは VLC が videoPanel の子ウィンドウとして描画する。
    /// </summary>
    internal sealed class MainForm : Form
    {
        private LibVlc _vlc;
        private readonly Timer _uiTimer;

        private MenuStrip _menuStrip;
        private Panel _videoPanel;
        private Panel _bottomPanel;
        private Button _playButton;
        private Button _stopButton;
        private Button _prevChapterButton;
        private Button _nextChapterButton;
        private Button _menuButton;
        private Label _timeLabel;
        private Label _titleChapterLabel;
        private TrackBar _seekBar;
        private TrackBar _volumeBar;
        private Button _muteButton;
        private ToolStripMenuItem _audioMenu;
        private ToolStripMenuItem _subtitleMenu;
        private ToolStripMenuItem _discMenu;

        private bool _fullscreen;
        private FormWindowState _previousWindowState;
        private bool _seekDragging;

        // 音楽CD（CDDA）再生中の状態。null ならCDモードではない。
        private string _cddaDevice;
        private int _cddaFirstTrack;   // 先頭の物理トラック番号（例: 1）
        private int _cddaTrackCount;   // 音声トラック数
        private int _cddaTrack;        // 現在のトラック（1～_cddaTrackCount）
        private List<CdTrack> _cdTracks;   // 曲名などのメタデータ（取得後）
        private ToolStripMenuItem _trackMenu;

        // 現在のメディア種別（メニュー操作の振り分けに使用）
        private bool _isDvdVideo;      // DVD-Video（タイトル0＝ルートメニュー）
        private bool _isBluRay;        // Blu-ray（POPUP ナビゲーション）
        private string _currentMediaPath;   // 再生中のファイルパス（リピート用）
        private int[] _cddaLengthsMs;       // TOC から得た曲の長さ

        /// <summary>リピートモード。</summary>
        private enum RepeatMode { Off, One, All }
        private RepeatMode _repeatMode = RepeatMode.Off;
        private Button _repeatButton;
        private ToolStripMenuItem _dvdNavMenu;

        /// <summary>起動時に再生するパス（ドロップや引数から）。</summary>
        public string InitialPlayPath;

        public MainForm()
        {
            Text = "DVDプレイヤー";
            Font = new Font("Meiryo UI", 9F);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 620);
            MinimumSize = new Size(560, 380);
            KeyPreview = true;
            AllowDrop = true;

            BuildMenu();
            BuildControls();

            _uiTimer = new Timer();
            _uiTimer.Interval = 400;
            _uiTimer.Tick += OnUiTimerTick;
            _uiTimer.Start();

            Load += OnLoad;
            FormClosing += OnFormClosing;
            KeyDown += OnKeyDown;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
        }

        // =====================================================================
        // UI 構築
        // =====================================================================

        private void BuildMenu()
        {
            _menuStrip = new MenuStrip();
            _menuStrip.Dock = DockStyle.Top;

            // --- ファイル ---
            ToolStripMenuItem fileMenu = new ToolStripMenuItem("ファイル(&F)");
            _discMenu = new ToolStripMenuItem("ディスク再生(&D)");
            _discMenu.DropDownItems.Add(new ToolStripMenuItem("（ディスクが入っていません）") { Enabled = false });
            _discMenu.DropDownOpening += RefreshDiscMenu;
            fileMenu.DropDownItems.Add(_discMenu);

            ToolStripMenuItem openFolder = new ToolStripMenuItem("DVDフォルダーを開く(&O)...");
            openFolder.Click += OnOpenDvdFolder;
            fileMenu.DropDownItems.Add(openFolder);

            ToolStripMenuItem openFile = new ToolStripMenuItem("音楽・動画ファイルを開く(&V)...");
            openFile.Click += OnOpenFile;
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(openFile);

            ToolStripMenuItem exit = new ToolStripMenuItem("終了(&X)");
            exit.Click += delegate { Close(); };
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(exit);

            // --- 再生 ---
            ToolStripMenuItem playbackMenu = new ToolStripMenuItem("再生(&P)");
            ToolStripMenuItem playPause = new ToolStripMenuItem("再生 / 一時停止(&P)", null,
                delegate { TogglePlayPause(); });
            ToolStripMenuItem stopItem = new ToolStripMenuItem("停止(&S)", null, delegate { StopPlayback(); });
            ToolStripMenuItem prevChapter = new ToolStripMenuItem("前のチャプター(&P)", null,
                delegate { PreviousSection(); });
            ToolStripMenuItem nextChapter = new ToolStripMenuItem("次のチャプター(&N)", null,
                delegate { NextSection(); });
            playbackMenu.DropDownItems.Add(playPause);
            playbackMenu.DropDownItems.Add(stopItem);
            playbackMenu.DropDownItems.Add(new ToolStripSeparator());
            playbackMenu.DropDownItems.Add(prevChapter);
            playbackMenu.DropDownItems.Add(nextChapter);

            // --- DVDメニュー（DVD/BD再生時のみ表示） ---
            ToolStripMenuItem dvdMenu = new ToolStripMenuItem("DVDメニュー(&M)");
            _dvdNavMenu = dvdMenu;
            dvdMenu.Visible = false;
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("上(&U)", null,
                delegate { SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Up); }); }));
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("下(&D)", null,
                delegate { SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Down); }); }));
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("左(&L)", null,
                delegate { SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Left); }); }));
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("右(&R)", null,
                delegate { SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Right); }); }));
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("決定(&E)", null,
                delegate { SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Activate); }); }));
            dvdMenu.DropDownItems.Add(new ToolStripSeparator());
            dvdMenu.DropDownItems.Add(new ToolStripMenuItem("メニューに戻る(&B)", null,
                delegate { ReturnToMenu(); }));

            // --- 音声・字幕 ---
            _audioMenu = new ToolStripMenuItem("音声(&A)");
            _audioMenu.DropDownItems.Add(new ToolStripMenuItem("（なし）") { Enabled = false });
            _audioMenu.DropDownOpening += delegate { RebuildTrackMenus(); };

            _subtitleMenu = new ToolStripMenuItem("字幕(&S)");
            _subtitleMenu.DropDownItems.Add(new ToolStripMenuItem("（なし）") { Enabled = false });
            _subtitleMenu.DropDownOpening += delegate { RebuildTrackMenus(); };

            ToolStripMenuItem muteItem = new ToolStripMenuItem("消音(&M)");
            muteItem.Click += delegate { ToggleMute(); };

            ToolStripMenuItem audioTop = new ToolStripMenuItem("音声・字幕(&T)");
            audioTop.DropDownItems.Add(_audioMenu);
            audioTop.DropDownItems.Add(_subtitleMenu);
            audioTop.DropDownItems.Add(new ToolStripSeparator());
            audioTop.DropDownItems.Add(muteItem);
            // 字幕が存在しない媒体では字幕メニューを灰色表示にする
            audioTop.DropDownOpening += delegate
            {
                SafeCall(delegate
                {
                    bool hasSubtitle = false;
                    if (_vlc != null)
                    {
                        foreach (TrackInfo t in _vlc.GetSubtitleTracks())
                        {
                            if (t.Id != -1) { hasSubtitle = true; break; }
                        }
                    }
                    _subtitleMenu.Enabled = hasSubtitle;
                });
            };

            // --- 表示 ---
            ToolStripMenuItem viewMenu = new ToolStripMenuItem("表示(&V)");
            ToolStripMenuItem fullscreen = new ToolStripMenuItem("全画面表示(&F)");
            fullscreen.ShortcutKeys = Keys.F11;
            fullscreen.Click += delegate { ToggleFullscreen(); };
            viewMenu.DropDownItems.Add(fullscreen);

            // --- トラック一覧（音楽CD再生中のみ表示） ---
            _trackMenu = new ToolStripMenuItem("トラック一覧(&K)");
            _trackMenu.Visible = false;
            _trackMenu.DropDownItems.Add(new ToolStripMenuItem("（取得中…）") { Enabled = false });

            // --- ヘルプ ---
            ToolStripMenuItem helpMenu = new ToolStripMenuItem("ヘルプ(&H)");
            ToolStripMenuItem about = new ToolStripMenuItem("バージョン情報(&A)...");
            about.Click += OnAbout;
            helpMenu.DropDownItems.Add(about);

            _menuStrip.Items.Add(fileMenu);
            _menuStrip.Items.Add(playbackMenu);
            _menuStrip.Items.Add(dvdMenu);
            _menuStrip.Items.Add(audioTop);
            _menuStrip.Items.Add(_trackMenu);
            _menuStrip.Items.Add(viewMenu);
            _menuStrip.Items.Add(helpMenu);
            MainMenuStrip = _menuStrip;
        }

        private void BuildControls()
        {
            _videoPanel = new Panel();
            _videoPanel.Dock = DockStyle.None;
            _videoPanel.BackColor = Color.Black;
            _videoPanel.MouseDoubleClick += OnVideoDoubleClick;

            _bottomPanel = new Panel();
            _bottomPanel.Dock = DockStyle.Bottom;
            _bottomPanel.Height = 72;

            _playButton = new Button();
            _playButton.Text = "再生";
            _playButton.Size = new Size(86, 30);
            _playButton.Location = new Point(8, 21);
            _playButton.Click += delegate { TogglePlayPause(); };

            _stopButton = new Button();
            _stopButton.Text = "停止";
            _stopButton.Size = new Size(60, 30);
            _stopButton.Location = new Point(98, 21);
            _stopButton.Click += delegate { StopPlayback(); };

            _prevChapterButton = new Button();
            _prevChapterButton.Text = "|◀ 章";
            _prevChapterButton.Size = new Size(64, 30);
            _prevChapterButton.Location = new Point(162, 21);
            _prevChapterButton.Click += delegate { PreviousSection(); };

            _nextChapterButton = new Button();
            _nextChapterButton.Text = "章 ▶|";
            _nextChapterButton.Size = new Size(64, 30);
            _nextChapterButton.Location = new Point(230, 21);
            _nextChapterButton.Click += delegate { NextSection(); };

            _menuButton = new Button();
            _menuButton.Text = "DVDメニュー";
            _menuButton.Size = new Size(96, 30);
            _menuButton.Location = new Point(298, 21);
            _menuButton.Visible = false;
            _menuButton.Click += delegate { ReturnToMenu(); };

            _repeatButton = new Button();
            _repeatButton.Text = "リピート:オフ";
            _repeatButton.Size = new Size(104, 30);
            _repeatButton.Location = new Point(756, 21); // LayoutBottomBar で再計算される
            _repeatButton.Click += delegate { ToggleRepeat(); };

            _timeLabel = new Label();
            _timeLabel.Text = "00:00 / 00:00";
            _timeLabel.AutoSize = true;
            _timeLabel.Location = new Point(404, 27);

            _seekBar = new TrackBar();
            _seekBar.Minimum = 0;
            _seekBar.Maximum = 1000;
            _seekBar.TickStyle = TickStyle.None;
            _seekBar.Location = new Point(490, 8);
            _seekBar.Width = 260;
            _seekBar.Enabled = false;
            _seekBar.MouseDown += delegate { _seekDragging = true; };
            _seekBar.MouseUp += OnSeekBarMouseUp;

            _volumeBar = new TrackBar();
            _volumeBar.Minimum = 0;
            _volumeBar.Maximum = 100;
            _volumeBar.TickStyle = TickStyle.None;
            _volumeBar.Size = new Size(90, 45);
            _volumeBar.Location = new Point(770, 8);
            _volumeBar.ValueChanged += OnVolumeChanged;

            _muteButton = new Button();
            _muteButton.Text = "🔇";
            _muteButton.Size = new Size(34, 30);
            _muteButton.Location = new Point(866, 21);
            _muteButton.Click += delegate { ToggleMute(); };

            _titleChapterLabel = new Label();
            _titleChapterLabel.Text = "";
            _titleChapterLabel.AutoSize = true;
            _titleChapterLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _titleChapterLabel.Location = new Point(8, 8);
            _titleChapterLabel.Visible = false; // 下部バーが狭いときの予備（現状非表示）

            _bottomPanel.Controls.Add(_playButton);
            _bottomPanel.Controls.Add(_stopButton);
            _bottomPanel.Controls.Add(_prevChapterButton);
            _bottomPanel.Controls.Add(_nextChapterButton);
            _bottomPanel.Controls.Add(_menuButton);
            _bottomPanel.Controls.Add(_repeatButton);
            _bottomPanel.Controls.Add(_timeLabel);
            _bottomPanel.Controls.Add(_seekBar);
            _bottomPanel.Controls.Add(_volumeBar);
            _bottomPanel.Controls.Add(_muteButton);

            Controls.Add(_menuStrip);
            Controls.Add(_bottomPanel);
            Controls.Add(_videoPanel);

            _bottomPanel.Resize += OnBottomPanelResize;
            Resize += delegate { LayoutVideoArea(); };
        }

        /// <summary>
        /// 映像エリアの位置と大きさを明示的に計算する。
        /// ドッキングの重なり順に依存すると、VLC の子ウィンドウが
        /// 下部コントロールバーを覆ってしまうため。
        /// </summary>
        private void LayoutVideoArea()
        {
            int top = _menuStrip.Visible ? _menuStrip.Height : 0;
            int bottom = _bottomPanel.Visible ? _bottomPanel.Height : 0;
            _videoPanel.SuspendLayout();
            _videoPanel.Location = new Point(0, top);
            _videoPanel.Size = new Size(ClientSize.Width, Math.Max(0, ClientSize.Height - top - bottom));
            _videoPanel.ResumeLayout();
        }

        /// <summary>
        /// 下部バーのレイアウトを現在の幅で計算し直す。
        /// 幅に応じて「全表示」と「縮小表示（時間ラベル非表示）」を切り替え、
        /// どの幅でもコントロールが重ならないようにする。
        /// </summary>
        private void LayoutBottomBar()
        {
            int width = _bottomPanel.ClientSize.Width;

            // 右側のクラスター（実際の幅から逆算）
            int muteX = width - 8 - 34;
            int volumeX = muteX - 4 - 90;
            int repeatX = volumeX - 4 - 104;
            _muteButton.Location = new Point(muteX, 21);
            _volumeBar.Location = new Point(volumeX, 8);
            _repeatButton.Location = new Point(repeatX, 21);

            bool wide = width >= 860;
            _timeLabel.Visible = wide;

            int seekX = wide ? 490 : 300;
            int seekRight = repeatX - 8;
            _seekBar.Location = new Point(seekX, 8);
            _seekBar.Width = Math.Max(60, seekRight - seekX);
        }

        private void OnBottomPanelResize(object sender, EventArgs e)
        {
            LayoutBottomBar();
        }

        /// <summary>リピートモードの切り替え（オフ → 1曲 → 全曲 → オフ）。</summary>
        private void ToggleRepeat()
        {
            if (_repeatMode == RepeatMode.Off)
            {
                _repeatMode = RepeatMode.One;
            }
            else if (_repeatMode == RepeatMode.One)
            {
                _repeatMode = RepeatMode.All;
            }
            else
            {
                _repeatMode = RepeatMode.Off;
            }

            _repeatButton.Text = _repeatMode == RepeatMode.One ? "リピート:1曲"
                : _repeatMode == RepeatMode.All ? "リピート:全曲"
                : "リピート:オフ";
        }

        /// <summary>DVD/BD 再生時のみ意味のある UI を表示/非表示にする。</summary>
        private void UpdateMediaButtons()
        {
            bool showMenu = _isDvdVideo || _isBluRay;
            _menuButton.Visible = showMenu;
            if (_dvdNavMenu != null)
            {
                _dvdNavMenu.Visible = showMenu;
            }
        }

        // =====================================================================
        // 初期化・終了
        // =====================================================================

        private void OnLoad(object sender, EventArgs e)
        {
            try
            {
                _vlc = new LibVlc();
                _vlc.CreatePlayer(_videoPanel.Handle);
                _vlc.Event += OnVlcEvent;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "初期化エラー",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
                return;
            }

            SafeCall(delegate
            {
                _volumeBar.Value = Math.Max(0, Math.Min(100, _vlc.Volume));
            });

            LayoutVideoArea();
            LayoutBottomBar();

            if (!string.IsNullOrEmpty(InitialPlayPath))
            {
                PlayPath(InitialPlayPath);
            }
            else
            {
                UpdateStatusText();
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _uiTimer.Stop();
            if (_vlc != null)
            {
                try
                {
                    _vlc.Dispose();
                }
                catch (Exception)
                {
                    // 終了時の後片付けの失敗は無視する。
                }
                _vlc = null;
            }
        }

        // =====================================================================
        // 再生操作
        // =====================================================================

        private void PlayPath(string path)
        {
            if (_vlc == null)
            {
                return;
            }

            _cddaDevice = null;
            _cdTracks = null;
            _isBluRay = false;
            _prevChapterButton.Text = "|◀ 章";
            _nextChapterButton.Text = "章 ▶|";
            UpdateTrackMenu();
            UpdateTitleBar();

            // .IFO ファイルが指定された場合は VIDEO_TS フォルダーを再生対象にする。
            if (string.Equals(Path.GetExtension(path), ".ifo",
                StringComparison.OrdinalIgnoreCase))
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    path = dir;
                }
            }

            // 録画ディスク（VRモード）のコピーワンス保護（CPRM）判定。
            // 暗号化された録画は緑色のノイズ画面になるだけのため、
            // 先に説明を表示して再生しない。
            if (string.Equals(Path.GetExtension(path), ".vro",
                StringComparison.OrdinalIgnoreCase) && IsVroScrambled(path))
            {
                MessageBox.Show(
                    "この録画ディスクはコピーワンス保護（CPRM）で暗号化されています。\n" +
                    "暗号化された録画は、録画したレコーダー以外では再生できません。\n\n" +
                    "（コピー許可の番組を録画したディスクは再生できます）",
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!_vlc.PlayPath(path))
            {
                MessageBox.Show("再生を開始できませんでした: " + path,
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // DVD-Video かどうかを記録しておく（メニュー戻り操作の振り分け用）
            _isDvdVideo = false;
            try
            {
                if (Directory.Exists(Path.Combine(path, "VIDEO_TS")) ||
                    string.Equals(Path.GetFileName(
                        path.TrimEnd('\\', '/')), "VIDEO_TS", StringComparison.OrdinalIgnoreCase))
                {
                    _isDvdVideo = true;
                }
            }
            catch (Exception)
            {
            }

            _currentMediaPath = path;   // リピート再生用に保持
            UpdateMediaButtons();

            SafeCall(delegate
            {
                // ユーザーが設定した音量を維持する。
                _vlc.Volume = _volumeBar.Value;
                _vlc.Muted = false;
                UpdatePlayButton();
            });
        }

        private void TogglePlayPause()
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                _vlc.TogglePause();
                UpdatePlayButton();
            });
        }

        private void StopPlayback()
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                _vlc.Stop();
                _cddaDevice = null;
                _cdTracks = null;
                _isDvdVideo = false;
                _isBluRay = false;
                _currentMediaPath = null;
                _prevChapterButton.Text = "|◀ 章";
                _nextChapterButton.Text = "章 ▶|";
                UpdatePlayButton();
                UpdateTrackMenu();
                UpdateTitleBar();
                UpdateMediaButtons();
                _titleChapterLabel.Text = "";
                _timeLabel.Text = "00:00 / 00:00";
                _seekBar.Value = 0;
                _seekBar.Enabled = false;
            });
        }

        /// <summary>
        /// メニューへ戻る。媒体によってコマンドが異なる:
        /// - DVD-Video: タイトル0 = ルートメニュー（dvdnav モジュールの仕様）
        /// - Blu-ray:   POPUP ナビゲーション（bluray モジュールがメニュー呼び出しとして扱う）
        /// libVLC の公開APIには DVD 用の MENU コマンドが無いためこの分岐が必要。
        /// </summary>
        private void ReturnToMenu()
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                if (_isBluRay)
                {
                    _vlc.Navigate(NativeMethods.NavigateMode.Popup);
                }
                else if (_isDvdVideo)
                {
                    _vlc.SetTitle(0);
                }
            });
        }

        /// <summary>
        /// 章（CDモードではトラック）を1つ戻る／進む。
        /// CDモードでは巡回: 1曲目で戻ると最終曲へ、最終曲で進むと1曲目へ。
        /// </summary>
        private void PreviousSection()
        {
            if (_vlc == null)
            {
                return;
            }

            if (_cddaDevice != null)
            {
                PlayCddaTrack(_cddaTrack <= 1 ? _cddaTrackCount : _cddaTrack - 1);
            }
            else
            {
                SafeCall(delegate { _vlc.PreviousChapter(); });
            }
        }

        private void NextSection()
        {
            if (_vlc == null)
            {
                return;
            }

            if (_cddaDevice != null)
            {
                PlayCddaTrack(_cddaTrack >= _cddaTrackCount ? 1 : _cddaTrack + 1);
            }
            else
            {
                SafeCall(delegate { _vlc.NextChapter(); });
            }
        }

        private void ToggleMute()
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                _vlc.Muted = !_vlc.Muted;
                _muteButton.Text = _vlc.Muted ? "🔊" : "🔇";
            });
        }

        private void OnOpenDvdFolder(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "VIDEO_TS フォルダーのある場所を選択してください";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    PlayPath(dialog.SelectedPath);
                }
            }
        }

        private void OnOpenFile(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "音楽・動画ファイルを開く";
                dialog.Filter =
                    "音楽・動画ファイル " +
                    "(*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.ifo;*.mpg;*.mpeg;" +
                    "*.vob;*.mp4;*.mkv;*.avi;*.wmv;*.mov;*.m2ts)|" +
                    "*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.ifo;*.mpg;*.mpeg;" +
                    "*.vob;*.mp4;*.mkv;*.avi;*.wmv;*.mov;*.m2ts|" +
                    "すべてのファイル (*.*)|*.*";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    PlayPath(dialog.FileName);
                }
            }
        }

        // =====================================================================
        // ディスク検出
        // =====================================================================

        private static bool IsDvdVideoDisc(DriveInfo drive)
        {
            try
            {
                return drive.IsReady &&
                    Directory.Exists(Path.Combine(drive.RootDirectory.FullName, "VIDEO_TS"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>無暗号化 Blu-ray（BDMV 構造）の判定。</summary>
        private static bool IsBluRayDisc(DriveInfo drive)
        {
            try
            {
                return drive.IsReady &&
                    Directory.Exists(Path.Combine(drive.RootDirectory.FullName, "BDMV"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// BD/DVDレコーダーで録画したディスク（VRモード / BDAV / AVCHD）の
        /// 再生対象ファイルを探す。見つからなければ null。
        /// </summary>
        private static string FindRecorderVideoFile(string root)
        {
            try
            {
                // VRモード（DVD_RTAV\VR_MOVIE.VRO）
                string vroDir = Path.Combine(root, "DVD_RTAV");
                if (Directory.Exists(vroDir))
                {
                    string[] vro = Directory.GetFiles(vroDir, "*.VRO");
                    if (vro.Length > 0)
                    {
                        return vro[0];
                    }
                }

                // BDAV（BDAV\STREAM\*.m2ts）と AVCHD（PRIVATE\AVCHD\BDMV\STREAM）
                string[] streamDirs = new string[]
                {
                    Path.Combine(root, "BDAV", "STREAM"),
                    Path.Combine(root, "PRIVATE", "AVCHD", "BDMV", "STREAM"),
                };

                foreach (string dir in streamDirs)
                {
                    if (!Directory.Exists(dir))
                    {
                        continue;
                    }

                    string[] files = Directory.GetFiles(dir, "*.m2ts");
                    if (files.Length == 0)
                    {
                        continue;
                    }

                    // 複数ある場合は最大のファイル＝本編
                    string largest = files[0];
                    long largestSize = 0;
                    foreach (string file in files)
                    {
                        FileInfo info = new FileInfo(file);
                        if (info.Length > largestSize)
                        {
                            largestSize = info.Length;
                            largest = file;
                        }
                    }
                    return largest;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        /// <summary>
        /// 録画ディスク（.vro）がコピーワンス保護（CPRM）で暗号化されているかを
        /// 推定する。通常の MPEG-2 なら GOP 1つ（シーケンスヘッダ 1個）あたり
        /// 10個以上のピクチャ開始コードがある。スクランブルされていると
        /// ピクチャデータの開始コードが破壊されて数が激減する。
        /// </summary>
        private static bool IsVroScrambled(string vroPath)
        {
            try
            {
                using (FileStream stream = new FileStream(
                    vroPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buffer = new byte[2097152]; // 先頭2MB
                    int read = 0;
                    while (read < buffer.Length)
                    {
                        int n = stream.Read(buffer, read, buffer.Length - read);
                        if (n <= 0)
                        {
                            break;
                        }
                        read += n;
                    }

                    int sequence = 0;
                    int picture = 0;
                    for (int i = 0; i < read - 4; i++)
                    {
                        if (buffer[i] == 0 && buffer[i + 1] == 0 && buffer[i + 2] == 1)
                        {
                            if (buffer[i + 3] == 0xB3)
                            {
                                sequence++;
                            }
                            else if (buffer[i + 3] == 0x00)
                            {
                                picture++;
                            }
                        }
                    }

                    // シーケンスヘッダが十分にあるのにピクチャが極端に少ない＝暗号化
                    return sequence >= 3 && picture < sequence * 4;
                }
            }
            catch (Exception)
            {
                return false; // 判定できない場合は再生を試みる
            }
        }

        /// <summary>
        /// 音楽CDのトラック情報を取得する。優先順位:
        /// 1. TOC 直接照会（マルチセッション対応・長さも判る）
        /// 2. TrackNN.cda 仮想ファイル（TOC が読めない環境向け）
        /// 戻り値: 音声トラック数（0 = 音楽CDではない）
        /// </summary>
        private static int GetAudioCdInfo(string root, out int firstTrack, out int[] lengthsMs)
        {
            // 1) TOC 照会
            CdToc toc = CdMetadata.ReadToc(root);
            if (toc != null && toc.AudioCount > 0)
            {
                firstTrack = toc.FirstAudioTrack;
                lengthsMs = toc.LengthsMs;
                return toc.AudioCount;
            }

            // 2) .cda ファイル（従来方式・長さは不明）
            firstTrack = 0;
            lengthsMs = null;
            try
            {
                string[] files = Directory.GetFiles(root, "Track*.cda");
                if (files.Length == 0)
                {
                    return 0;
                }

                int firstCda = int.MaxValue;
                foreach (string file in files)
                {
                    // "Track01.cda" の 01 部分を取り出す
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (name.Length >= 6)
                    {
                        int number;
                        if (int.TryParse(name.Substring(5), out number) && number < firstCda)
                        {
                            firstCda = number;
                        }
                    }
                }

                if (firstCda == int.MaxValue)
                {
                    return 0;
                }

                firstTrack = firstCda;
                return files.Length;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// データディスク上の音楽・動画ファイル（最大のもの）を探す。
        /// エンハンストCDのおまけ動画や、写真店の配布ディスク等で使用。
        /// </summary>
        private static string FindDataDiscVideoFile(string root)
        {
            try
            {
                string[] patterns = new string[]
                {
                    "*.mp3", "*.wav", "*.wma", "*.m4a", "*.aac", "*.flac", "*.ogg",
                    "*.mpg", "*.mpeg", "*.vob", "*.mp4", "*.mkv", "*.avi",
                    "*.wmv", "*.mov", "*.m2ts", "*.ts", "*.vro",
                };

                string largest = null;
                long largestSize = 0;
                foreach (string pattern in patterns)
                {
                    foreach (string file in Directory.GetFiles(root, pattern))
                    {
                        FileInfo info = new FileInfo(file);
                        if (info.Length > largestSize)
                        {
                            largestSize = info.Length;
                            largest = file;
                        }
                    }
                }
                return largest;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // =====================================================================
        // Blu-ray
        // =====================================================================

        /// <summary>
        /// Blu-ray の暗号化（AACS）を推定する。
        /// 無暗号化の .m2ts は 192バイト間隔で TS 同期バイト 0x47 が並ぶ。
        /// 暗号化されていると同期パターンが消えるため、これで判別する。
        /// </summary>
        private static bool LooksEncrypted(string m2tsPath)
        {
            try
            {
                using (FileStream stream = new FileStream(
                    m2tsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buffer = new byte[4 + 192 * 3];
                    int read = 0;
                    while (read < buffer.Length)
                    {
                        int n = stream.Read(buffer, read, buffer.Length - read);
                        if (n <= 0)
                        {
                            break;
                        }
                        read += n;
                    }

                    // 先頭4バイトは TP_extra_header、その後 0x47 が192バイトごと
                    return !(buffer.Length == read &&
                        buffer[4] == 0x47 && buffer[4 + 192] == 0x47 &&
                        buffer[4 + 384] == 0x47);
                }
            }
            catch (Exception)
            {
                return false; // 判定できない場合は再生を試みる
            }
        }

        /// <summary>Blu-ray（無暗号化BD）を再生する。メニュー付きで最初のタイトルから始まる。</summary>
        private void PlayBluRay(string root)
        {
            // 暗号化（AACS）チェック: 暗号化ディスクは黄緑色のノイズ画面に
            // なるだけなので、先に説明を表示して再生しない。
            try
            {
                string streamDir = Path.Combine(root, "BDMV", "STREAM");
                if (Directory.Exists(streamDir))
                {
                    string[] files = Directory.GetFiles(streamDir, "*.m2ts");
                    if (files.Length > 0 && LooksEncrypted(files[0]))
                    {
                        MessageBox.Show(
                            "この Blu-ray ディスクは暗号化（AACS）されています。\n" +
                            "市販の映画BDなど暗号化されたディスクは、法的な制約により\n" +
                            "当アプリでは再生できません。\n\n" +
                            "（自作のBD-Rやレコーダー録画ディスクは対応しています）",
                            "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }
            catch (Exception)
            {
            }

            string device = root.TrimEnd('\\', '/'); // "E:\" → "E:"
            _isBluRay = true;
            _isDvdVideo = false;
            _cddaDevice = null;
            _cdTracks = null;
            _currentMediaPath = null;
            _prevChapterButton.Text = "|◀ 章";
            _nextChapterButton.Text = "章 ▶|";
            UpdateTrackMenu();
            UpdateTitleBar();
            UpdateMediaButtons();

            if (!_vlc.PlayMrl("bluray:///" + device))
            {
                MessageBox.Show(
                    "Blu-ray の再生を開始できませんでした。",
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SafeCall(delegate
            {
                _vlc.Volume = _volumeBar.Value;
                _vlc.Muted = false;
                UpdatePlayButton();
            });
        }

        // =====================================================================
        // 音楽CD
        // =====================================================================

        /// <summary>音楽CDの再生を1曲目から開始する。</summary>
        private void PlayAudioCd(string root)
        {
            int first;
            int[] lengths;
            int count = GetAudioCdInfo(root, out first, out lengths);
            if (count == 0)
            {
                MessageBox.Show("このディスクには音声トラックが見つかりません。",
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _cddaDevice = root.TrimEnd('\\', '/'); // "E:\" → "E:"
            _cddaFirstTrack = first;
            _cddaTrackCount = count;
            _cddaTrack = 1;   // UpdateTitleBar が参照する前に確定させておく
            _cddaLengthsMs = lengths;
            _isDvdVideo = false;
            _isBluRay = false;
            _currentMediaPath = null;

            // 曲名取得前の仮リスト（番号と長さだけ）
            List<CdTrack> fallback = new List<CdTrack>();
            for (int i = 0; i < count; i++)
            {
                CdTrack t = new CdTrack();
                t.Number = i + 1;
                t.DurationMs = (lengths != null && i < lengths.Length) ? lengths[i] : 0;
                fallback.Add(t);
            }
            _cdTracks = fallback;

            _prevChapterButton.Text = "|◀ 曲";
            _nextChapterButton.Text = "曲 ▶|";
            UpdateTrackMenu();
            UpdateTitleBar();
            UpdateMediaButtons();
            PlayCddaTrack(1);

            // 曲名・アーティスト取得は時間がかかるため裏で行う。
            // 1) アプリ内蔵の MusicBrainz クライアント（ディスクID完全一致で
            //    複数枚組でも正しい枚の情報を取得できる）
            // 2) VLC による CD-TEXT 読み取り（ディスク内蔵・オフライン）
            string device = _cddaDevice;
            CdToc tocData = CdMetadata.ReadToc(root);
            string discId = CdMetadata.ComputeDiscId(tocData);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                CdMeta mb = null;
                List<CdTrack> cdtext = null;
                try
                {
                    mb = CdMetadata.LookupMusicBrainz(discId, tocData);
                }
                catch (Exception)
                {
                    mb = null;
                }

                try
                {
                    cdtext = _vlc.ScanCdTracks(device, 15000);
                }
                catch (Exception)
                {
                    cdtext = null;
                }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        OnCdMetadataDone(device, mb, cdtext);
                    });
                }
                catch (Exception)
                {
                    // フォーム破棄後は無視
                }
            });
        }

        /// <summary>
        /// メタデータ取得完了。MusicBrainz（正しい枚の情報）を優先し、
        /// 無ければ CD-TEXT、どちらも無ければ「トラック n」のまま。
        /// </summary>
        private void OnCdMetadataDone(string device, CdMeta mb, List<CdTrack> cdtext)
        {
            if (_cddaDevice != device)
            {
                return; // 既に別のメディアに切り替わっている
            }

            bool mbOk = mb != null && mb.Titles.Count == _cddaTrackCount;
            bool cdtextOk = cdtext != null && cdtext.Count == _cddaTrackCount;
            if (!mbOk && !cdtextOk)
            {
                return;
            }

            for (int i = 0; i < _cddaTrackCount; i++)
            {
                CdTrack track = _cdTracks[i];

                if (mbOk)
                {
                    track.Title = mb.Titles[i];
                    track.Artist = mb.Artists[i];
                }

                if (string.IsNullOrEmpty(track.Title) && cdtextOk)
                {
                    track.Title = cdtext[i].Title;
                    track.Artist = cdtext[i].Artist;
                }

                // 曲の長さは TOC の値で確定させる
                if (_cddaLengthsMs != null && i < _cddaLengthsMs.Length)
                {
                    track.DurationMs = _cddaLengthsMs[i];
                }
            }

            if (mbOk && !string.IsNullOrEmpty(mb.Album))
            {
                _cdTracks[0].Album = mb.AlbumDisplay;
            }
            else if (cdtextOk && !string.IsNullOrEmpty(cdtext[0].Album))
            {
                _cdTracks[0].Album = cdtext[0].Album;
            }

            UpdateTrackMenu();
            UpdateTitleBar();
        }

        private void PlayCddaTrack(int track)
        {
            if (_vlc == null || _cddaDevice == null)
            {
                return;
            }

            if (track < 1)
            {
                track = 1;
            }
            if (track > _cddaTrackCount)
            {
                track = _cddaTrackCount;
            }

            _cddaTrack = track;

            // VLC の cdda-track は物理トラック番号で指定する
            //（データトラックが先頭にあるCDでは Track02.cda から始まる等）。
            int physical = _cddaFirstTrack + track - 1;

            if (!_vlc.PlayCdda(_cddaDevice, physical))
            {
                MessageBox.Show("音楽CDの再生を開始できませんでした。",
                    "DVDプレイヤー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SafeCall(delegate
            {
                _vlc.Volume = _volumeBar.Value;
                _vlc.Muted = false;
                UpdatePlayButton();
                UpdateTrackMenu();
                UpdateTitleBar();
            });
        }

        /// <summary>トラック一覧メニューを最新の状態に作り直す。</summary>
        private void UpdateTrackMenu()
        {
            _trackMenu.DropDownItems.Clear();

            if (_cddaDevice == null)
            {
                _trackMenu.Visible = false;
                return;
            }

            _trackMenu.Visible = true;

            if (_cdTracks == null)
            {
                _trackMenu.DropDownItems.Add(
                    new ToolStripMenuItem("トラック " + _cddaTrack + "/" + _cddaTrackCount +
                        "（曲名情報なし）") { Enabled = false });
                return;
            }

            for (int i = 0; i < _cdTracks.Count; i++)
            {
                CdTrack track = _cdTracks[i];
                string text = string.Format("{0:00}. {1}", track.Number, track.DisplayName);
                if (track.DurationMs > 0)
                {
                    int totalSeconds = (int)(track.DurationMs / 1000);
                    text += string.Format("  [{0}:{1:00}]", totalSeconds / 60, totalSeconds % 60);
                }

                ToolStripMenuItem item = new ToolStripMenuItem(text);
                item.Checked = track.Number == _cddaTrack;
                int captured = track.Number;
                item.Click += delegate { PlayCddaTrack(captured); };
                _trackMenu.DropDownItems.Add(item);
            }
        }

        /// <summary>タイトルバーに現在の曲目を表示する。</summary>
        private void UpdateTitleBar()
        {
            if (_cddaDevice == null)
            {
                Text = "DVDプレイヤー";
                return;
            }

            CdTrack track = null;
            if (_cdTracks != null && _cddaTrack >= 1 && _cddaTrack - 1 < _cdTracks.Count)
            {
                track = _cdTracks[_cddaTrack - 1];
            }

            string name = track != null && !string.IsNullOrEmpty(track.Title)
                ? track.Title + (string.IsNullOrEmpty(track.Artist) ? "" : " - " + track.Artist)
                : "トラック " + _cddaTrack;

            string album = track != null && !string.IsNullOrEmpty(track.Album)
                ? "  [" + track.Album + "]"
                : "";

            Text = name + album + " (" + _cddaTrack + "/" + _cddaTrackCount + ") - DVDプレイヤー";
        }

        // =====================================================================
        // ディスクメニュー
        // =====================================================================

        private void RefreshDiscMenu(object sender, EventArgs e)
        {
            _discMenu.DropDownItems.Clear();

            bool found = false;
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.CDRom)
                    {
                        continue;
                    }

                    string root = drive.RootDirectory.FullName; // 例: E:\
                    string label = root;
                    try
                    {
                        if (drive.IsReady && !string.IsNullOrEmpty(drive.VolumeLabel))
                        {
                            label = root + " (" + drive.VolumeLabel + ")";
                        }
                    }
                    catch (Exception)
                    {
                    }

                    // ディスクの種類を判定してメニュー表示を変える
                    string kind = null;
                    string recorderFile = null;
                    string bonusVideoFile = null;
                    if (IsBluRayDisc(drive))
                    {
                        kind = "Blu-ray";
                    }
                    else if (IsDvdVideoDisc(drive))
                    {
                        kind = "DVD";
                    }
                    else if (drive.IsReady)
                    {
                        int first;
                        int[] lengths;
                        int tracks = GetAudioCdInfo(root, out first, out lengths);
                        if (tracks > 0)
                        {
                            kind = "音楽CD " + tracks + "曲";
                            // エンハンストCD: おまけ動画も項目として出す
                            bonusVideoFile = FindDataDiscVideoFile(root);
                        }
                        else
                        {
                            recorderFile = FindRecorderVideoFile(root);
                            if (recorderFile != null)
                            {
                                kind = "録画ディスク";
                            }
                            else
                            {
                                recorderFile = FindDataDiscVideoFile(root);
                                if (recorderFile != null)
                                {
                                    kind = "データディスク（動画）";
                                }
                            }
                        }
                    }

                    ToolStripMenuItem item = new ToolStripMenuItem("再生: " + label +
                        (kind != null ? " [" + kind + "]" : ""));
                    item.Enabled = drive.IsReady;
                    string captured = root;
                    string capturedKind = kind;
                    string capturedRecorderFile = recorderFile;
                    item.Click += delegate
                    {
                        if (capturedKind == "Blu-ray")
                        {
                            PlayBluRay(captured);
                        }
                        else if (capturedKind == "DVD")
                        {
                            PlayPath(captured);
                        }
                        else if (capturedKind != null && capturedKind.StartsWith("音楽CD"))
                        {
                            PlayAudioCd(captured);
                        }
                        else if (capturedRecorderFile != null)
                        {
                            PlayPath(capturedRecorderFile);
                        }
                        else
                        {
                            PlayPath(captured);
                        }
                    };
                    _discMenu.DropDownItems.Add(item);
                    found = true;

                    // エンハンストCDのおまけ動画
                    if (bonusVideoFile != null)
                    {
                        ToolStripMenuItem bonus = new ToolStripMenuItem(
                            "おまけ動画を再生 [" + Path.GetFileName(bonusVideoFile) + "]");
                        string capturedBonus = bonusVideoFile;
                        bonus.Click += delegate { PlayPath(capturedBonus); };
                        _discMenu.DropDownItems.Add(bonus);
                    }
                }
            }
            catch (Exception)
            {
            }

            if (!found)
            {
                _discMenu.DropDownItems.Add(
                    new ToolStripMenuItem("（光学ドライブが見つかりません）") { Enabled = false });
            }
        }

        // =====================================================================
        // トラック（音声・字幕）メニュー
        // =====================================================================

        private void RebuildTrackMenus()
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                int currentAudio = _vlc.AudioTrack;
                _audioMenu.DropDownItems.Clear();
                List<TrackInfo> audioTracks = _vlc.GetAudioTracks();
                if (audioTracks.Count == 0)
                {
                    _audioMenu.DropDownItems.Add(
                        new ToolStripMenuItem("（音声トラックなし）") { Enabled = false });
                }
                else
                {
                    foreach (TrackInfo track in audioTracks)
                    {
                        if (track.Id == -1)
                        {
                            continue; // 「無効」エントリは表示しない
                        }
                        ToolStripMenuItem item = new ToolStripMenuItem(track.Name);
                        item.Checked = track.Id == currentAudio;
                        int captured = track.Id;
                        item.Click += delegate { SafeCall(delegate { _vlc.AudioTrack = captured; }); };
                        _audioMenu.DropDownItems.Add(item);
                    }
                }

                int currentSpu = _vlc.SubtitleTrack;
                _subtitleMenu.DropDownItems.Clear();

                ToolStripMenuItem off = new ToolStripMenuItem("オフ");
                off.Checked = currentSpu < 0;
                off.Click += delegate { SafeCall(delegate { _vlc.SubtitleTrack = -1; }); };
                _subtitleMenu.DropDownItems.Add(off);

                List<TrackInfo> spuTracks = _vlc.GetSubtitleTracks();
                foreach (TrackInfo track in spuTracks)
                {
                    if (track.Id == -1)
                    {
                        continue;
                    }
                    ToolStripMenuItem item = new ToolStripMenuItem(track.Name);
                    item.Checked = track.Id == currentSpu;
                    int captured = track.Id;
                    item.Click += delegate { SafeCall(delegate { _vlc.SubtitleTrack = captured; }); };
                    _subtitleMenu.DropDownItems.Add(item);
                }
            });
        }

        // =====================================================================
        // イベント・タイマー
        // =====================================================================

        /// <summary>VLC のスレッドから呼ばれる。UI へは BeginInvoke で受け渡す。</summary>
        private void OnVlcEvent(int eventType)
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (eventType == NativeMethods.EventType.MediaPlayerPlaying ||
                        eventType == NativeMethods.EventType.MediaPlayerPaused ||
                        eventType == NativeMethods.EventType.MediaPlayerEndReached ||
                        eventType == NativeMethods.EventType.MediaPlayerStopped)
                    {
                        UpdatePlayButton();
                    }

                    // 終了時の動作: リピート / 次のトラック・ファイルへ
                    if (eventType == NativeMethods.EventType.MediaPlayerEndReached)
                    {
                        if (_cddaDevice != null)
                        {
                            if (_repeatMode == RepeatMode.One)
                            {
                                PlayCddaTrack(_cddaTrack);
                            }
                            else if (_cddaTrack < _cddaTrackCount)
                            {
                                PlayCddaTrack(_cddaTrack + 1);
                            }
                            else if (_repeatMode == RepeatMode.All)
                            {
                                PlayCddaTrack(1);
                            }
                        }
                        else if (_repeatMode != RepeatMode.Off &&
                            !string.IsNullOrEmpty(_currentMediaPath) &&
                            !_isDvdVideo && !_isBluRay)
                        {
                            // 音楽・動画ファイルのリピート
                            PlayPath(_currentMediaPath);
                        }
                    }

                    if (eventType == NativeMethods.EventType.MediaPlayerEncounteredError)
                    {
                        UpdateStatusText();
                    }

                    UpdateStatusText();
                });
            }
            catch (Exception)
            {
                // フォーム破棄直後の BeginInvoke は失敗することがある。無視する。
            }
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            if (_vlc == null)
            {
                return;
            }

            NativeMethods.VlcState state = _vlc.State;

            long length = _vlc.LengthMilliseconds;
            long time = _vlc.TimeMilliseconds;
            if (time < 0)
            {
                time = 0;
            }

            _timeLabel.Text = FormatTime(time) + " / " + FormatTime(length);

            bool seekable = _vlc.IsSeekable && length > 0;
            if (_seekBar.Enabled != seekable)
            {
                _seekBar.Enabled = seekable;
            }

            if (seekable && !_seekDragging)
            {
                float position = _vlc.Position;
                if (position >= 0f && position <= 1f)
                {
                    int value = (int)(position * (_seekBar.Maximum - _seekBar.Minimum));
                    try
                    {
                        _seekBar.Value = Math.Max(_seekBar.Minimum, Math.Min(_seekBar.Maximum, value));
                    }
                    catch (Exception)
                    {
                        // 範囲外の値は無視する。
                    }
                }
            }

            int title = _vlc.Title;
            int titleCount = _vlc.TitleCount;
            int chapter = _vlc.Chapter;
            int chapterCount = _vlc.ChapterCount;

            string titleText = "";
            if (_cddaDevice != null)
            {
                // 音楽CDモード：トラック番号を自分で管理している
                titleText = "トラック " + _cddaTrack + "/" + _cddaTrackCount;
            }
            else if (title >= 0)
            {
                titleText = "タイトル " + (title + 1);
                if (titleCount > 0)
                {
                    titleText += "/" + titleCount;
                }
                if (chapter >= 0)
                {
                    titleText += "  チャプター " + (chapter + 1);
                    if (chapterCount > 0)
                    {
                        titleText += "/" + chapterCount;
                    }
                }
            }
            _titleChapterLabel.Text = titleText;
        }

        private void UpdatePlayButton()
        {
            if (_vlc == null)
            {
                return;
            }

            _playButton.Text = _vlc.IsPlaying ? "一時停止" : "再生";
        }

        private static string FormatTime(long milliseconds)
        {
            if (milliseconds <= 0)
            {
                return "00:00";
            }

            long totalSeconds = milliseconds / 1000;
            long hours = totalSeconds / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;

            if (hours > 0)
            {
                return string.Format("{0}:{1:00}:{2:00}", hours, minutes, seconds);
            }
            return string.Format("{0:00}:{1:00}", minutes, seconds);
        }

        // =====================================================================
        // シーク・音量
        // =====================================================================

        private void OnSeekBarMouseUp(object sender, MouseEventArgs e)
        {
            if (!_seekDragging)
            {
                return;
            }
            _seekDragging = false;

            if (_vlc == null)
            {
                return;
            }

            float fraction = (_seekBar.Value - _seekBar.Minimum) /
                (float)(_seekBar.Maximum - _seekBar.Minimum);
            SafeCall(delegate { _vlc.Position = fraction; });
        }

        private void OnVolumeChanged(object sender, EventArgs e)
        {
            if (_vlc == null)
            {
                return;
            }

            SafeCall(delegate
            {
                _vlc.Volume = _volumeBar.Value;
                if (_vlc.Muted && _volumeBar.Value > 0)
                {
                    _vlc.Muted = false;
                    _muteButton.Text = "🔇";
                }
            });
        }

        // =====================================================================
        // 全画面
        // =====================================================================

        private void ToggleFullscreen()
        {
            if (_fullscreen)
            {
                _menuStrip.Visible = true;
                _bottomPanel.Visible = true;
                WindowState = _previousWindowState;
                FormBorderStyle = FormBorderStyle.Sizable;
                _fullscreen = false;
            }
            else
            {
                _previousWindowState = WindowState;
                _menuStrip.Visible = false;
                _bottomPanel.Visible = false;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
                _fullscreen = true;
                Activate();
            }

            LayoutVideoArea();
        }

        private void OnVideoDoubleClick(object sender, MouseEventArgs e)
        {
            ToggleFullscreen();
        }

        // =====================================================================
        // キー操作・ドラッグ&ドロップ
        // =====================================================================

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (_vlc == null)
            {
                return;
            }

            switch (e.KeyCode)
            {
                case Keys.Up:
                    SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Up); });
                    e.Handled = true;
                    break;
                case Keys.Down:
                    SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Down); });
                    e.Handled = true;
                    break;
                case Keys.Left:
                    SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Left); });
                    e.Handled = true;
                    break;
                case Keys.Right:
                    SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Right); });
                    e.Handled = true;
                    break;
                case Keys.Enter:
                    SafeCall(delegate { _vlc.Navigate(NativeMethods.NavigateMode.Activate); });
                    e.Handled = true;
                    break;
                case Keys.Escape:
                    if (_fullscreen)
                    {
                        ToggleFullscreen();
                        e.Handled = true;
                    }
                    break;
                case Keys.Space:
                    TogglePlayPause();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.M:
                    ToggleMute();
                    e.Handled = true;
                    break;
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0)
            {
                PlayPath(files[0]);
            }
        }

        // =====================================================================
        // その他
        // =====================================================================

        private void OnAbout(object sender, EventArgs e)
        {
            string vlcVersion = _vlc != null ? _vlc.Version : "不明";
            MessageBox.Show(
                "DVDプレイヤー バージョン 1.0\r\n\r\n" +
                "再生エンジン: libVLC " + vlcVersion + "\r\n\r\n" +
                "このアプリは VideoLAN の libVLC（LGPL 2.1）を使用しています。\r\n" +
                "VLC および VideoLAN は VideoLAN.org の商標です。\r\n" +
                "libVLC のライセンス詳細は vlc フォルダー内のライセンスファイルを参照してください。",
                "バージョン情報", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// ネイティブ呼び出しでの予期しない例外で UI が死なないようにする。
        /// </summary>
        private void SafeCall(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                try
                {
                    MessageBox.Show(ex.Message, "エラー",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch (Exception)
                {
                }
            }
        }
    }
}
