using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DvdPlayer
{
    /// <summary>libVLC で再生するトラック（音声・字幕）の情報。</summary>
    internal sealed class TrackInfo
    {
        public int Id;
        public string Name;

        public TrackInfo(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    /// <summary>音楽CDの1トラック分の情報（メタデータ付き）。</summary>
    internal sealed class CdTrack
    {
        public int Number;          // 1始まりの連番（.cda と同じ順）
        public string Title = "";   // 曲名（CD-TEXT または MusicBrainz）
        public string Artist = "";
        public string Album = "";
        public long DurationMs;

        public string DisplayName
        {
            get
            {
                string baseName = string.IsNullOrEmpty(Title)
                    ? "トラック " + Number
                    : Title;
                if (!string.IsNullOrEmpty(Artist))
                {
                    baseName += " - " + Artist;
                }
                return baseName;
            }
        }
    }

    /// <summary>
    /// libVLC のインスタンス・メディアプレイヤーを包む薄いラッパー。
    /// 生成から解放までの所有権と、よく使う操作をここに集約する。
    /// </summary>
    internal sealed class LibVlc : IDisposable
    {
        private IntPtr _libvlc;
        private IntPtr _player;
        private GCHandle _eventTargetHandle;
        private NativeMethods.VlcEventCallback _eventCallback;
        private bool _disposed;

        /// <summary>libVLC のイベントを UI 側へ渡すためのコールバック（VLC のスレッドから来る）</summary>
        public event Action<int> Event;

        public LibVlc()
        {
            _libvlc = NativeMethods.libvlc_new(0, null);
            if (_libvlc == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "libvlc の初期化に失敗しました。vlc フォルダーが exe と同じ場所にあるか確認してください。");
            }
        }

        public string Version
        {
            get
            {
                try
                {
                    return NativeMethods.libvlc_get_version();
                }
                catch (Exception)
                {
                    return "不明";
                }
            }
        }

        /// <summary>映像を描画するウィンドウハンドルを指定してプレイヤーを初期化する。</summary>
        public void CreatePlayer(IntPtr videoWindowHandle)
        {
            _player = NativeMethods.libvlc_media_player_new(_libvlc);
            if (_player == IntPtr.Zero)
            {
                throw new InvalidOperationException("メディアプレイヤーの生成に失敗しました。");
            }

            NativeMethods.libvlc_media_player_set_hwnd(_player, videoWindowHandle);

            // キー入力はアプリ側で処理する（VLC のホットキーと衝突しないように無効化）。
            NativeMethods.libvlc_video_set_key_input(_player, 0);
            // マウス入力は VLC に渡す（DVD メニューのボタンをクリックできるようにする）。
            NativeMethods.libvlc_video_set_mouse_input(_player, 1);
            // 再生開始時に表示される映像タイトル文字列を無効化。
            NativeMethods.libvlc_media_player_set_video_title_display(
                _player, NativeMethods.PositionDisable, 0);

            AttachEvents();
        }

        private void AttachEvents()
        {
            IntPtr manager = NativeMethods.libvlc_media_player_event_manager(_player);
            _eventCallback = OnVlcEvent;
            _eventTargetHandle = GCHandle.Alloc(this);

            int[] types = new int[]
            {
                NativeMethods.EventType.MediaPlayerPlaying,
                NativeMethods.EventType.MediaPlayerPaused,
                NativeMethods.EventType.MediaPlayerStopped,
                NativeMethods.EventType.MediaPlayerEndReached,
                NativeMethods.EventType.MediaPlayerEncounteredError,
                NativeMethods.EventType.MediaPlayerTitleChanged,
                NativeMethods.EventType.MediaPlayerVout,
                NativeMethods.EventType.MediaPlayerESAdded,
                NativeMethods.EventType.MediaPlayerESSelected,
                NativeMethods.EventType.MediaPlayerChapterChanged,
            };

            foreach (int type in types)
            {
                NativeMethods.libvlc_event_attach(
                    manager, type, _eventCallback, GCHandle.ToIntPtr(_eventTargetHandle));
            }
        }

        private void OnVlcEvent(IntPtr evt, IntPtr userData)
        {
            int type = Marshal.ReadInt32(evt);
            Action<int> handler = Event;
            if (handler != null)
            {
                handler(type);
            }
        }

        /// <summary>
        /// パスを指定して再生を開始する。
        /// ドライブのルート（例: E:\）、VIDEO_TS の親フォルダー、
        /// 動画ファイルを渡すと VLC が内容を判定して再生する。
        /// </summary>
        public bool PlayPath(string path)
        {
            if (_player == IntPtr.Zero || string.IsNullOrEmpty(path))
            {
                return false;
            }

            NativeMethods.libvlc_media_player_stop(_player);

            IntPtr media = NativeMethods.libvlc_media_new_path(_libvlc, path);
            if (media == IntPtr.Zero)
            {
                return false;
            }

            NativeMethods.libvlc_media_player_set_media(_player, media);
            NativeMethods.libvlc_media_release(media);

            return NativeMethods.libvlc_media_player_play(_player) == 0;
        }

        /// <summary>
        /// 音楽CD（CDDA）の指定トラックを再生する。
        /// device は "E:" のようなドライブ文字、track は物理トラック番号。
        /// MRL はスラッシュ3本（cdda:///E:）であること：2本だとドライブ文字が
        /// ホスト名側に解釈されてデバイスとして渡らない（実機確認済み）。
        /// トラックは ":cdda-track=N" オプション（物理トラック番号）で指定する。
        /// </summary>
        public bool PlayCdda(string device, int track)
        {
            if (_player == IntPtr.Zero || string.IsNullOrEmpty(device))
            {
                return false;
            }

            NativeMethods.libvlc_media_player_stop(_player);

            IntPtr media = NativeMethods.libvlc_media_new_location(_libvlc, "cdda:///" + device);
            if (media == IntPtr.Zero)
            {
                return false;
            }

            NativeMethods.libvlc_media_add_option(media, ":cdda-track=" + track);

            NativeMethods.libvlc_media_player_set_media(_player, media);
            NativeMethods.libvlc_media_release(media);

            return NativeMethods.libvlc_media_player_play(_player) == 0;
        }

        /// <summary>
        /// MRL を直接指定して再生する（Blu-ray など）。
        /// スラッシュ3本の形式（例: bluray:///E:）でデバイスを渡すこと。
        /// </summary>
        public bool PlayMrl(string mrl)
        {
            if (_player == IntPtr.Zero || string.IsNullOrEmpty(mrl))
            {
                return false;
            }

            NativeMethods.libvlc_media_player_stop(_player);

            IntPtr media = NativeMethods.libvlc_media_new_location(_libvlc, mrl);
            if (media == IntPtr.Zero)
            {
                return false;
            }

            NativeMethods.libvlc_media_player_set_media(_player, media);
            NativeMethods.libvlc_media_release(media);

            return NativeMethods.libvlc_media_player_play(_player) == 0;
        }

        /// <summary>
        /// 音楽CDのトラック一覧とメタデータ（曲名・アーティスト）を取得する。
        /// 仕組み: cdda:// の「ディスク全体」MRL を専用プレイヤーで短時間再生
        /// すると、VLC がディレクトリとしてトラック一覧を展開し、CD-TEXT と
        /// （ネットワーク許可時）MusicBrainz から曲名を取得する。
        /// ※ parse_with_options は cdda:// を「解析不要」(status=skipped)として
        ///   却下するためこの方式としている（実機確認済み）。
        /// 時間がかかるため UI スレッド以外から呼ぶこと。
        /// </summary>
        public List<CdTrack> ScanCdTracks(string device, int timeoutMs)
        {
            List<CdTrack> result = new List<CdTrack>();
            if (_libvlc == IntPtr.Zero || string.IsNullOrEmpty(device))
            {
                return result;
            }

            IntPtr media = NativeMethods.libvlc_media_new_location(_libvlc, "cdda:///" + device);
            if (media == IntPtr.Zero)
            {
                return result;
            }

            IntPtr scanner = IntPtr.Zero;
            try
            {
                // 専用プレイヤー（映像・音声なしのスキャン用）
                scanner = NativeMethods.libvlc_media_player_new(_libvlc);
                if (scanner == IntPtr.Zero)
                {
                    return result;
                }

                // ネットワーク照会はアプリ側の MusicBrainz クライアントが行うため、
                // VLC のスキャンではディスク内蔵の CD-TEXT のみを対象とする。
                // （VLC の MusicBrainz 取得は「常にリリースの1枚目を採用」する
                //   実装のため、複数枚組の2枚目で1枚目の曲名を返す問題がある）
                NativeMethods.libvlc_media_add_option(media, ":metadata-network-access=0");
                NativeMethods.libvlc_media_player_set_media(scanner, media);
                NativeMethods.libvlc_media_player_play(scanner);

                // トラック一覧が生成されるのを待つ
                IntPtr list = IntPtr.Zero;
                int waited = 0;
                while (waited < timeoutMs)
                {
                    System.Threading.Thread.Sleep(500);
                    waited += 500;
                    list = NativeMethods.libvlc_media_subitems(media);
                    if (list != IntPtr.Zero &&
                        NativeMethods.libvlc_media_list_count(list) > 0)
                    {
                        break;
                    }
                    if (list != IntPtr.Zero)
                    {
                        NativeMethods.libvlc_media_list_release(list);
                        list = IntPtr.Zero;
                    }
                }

                NativeMethods.libvlc_media_player_stop(scanner);

                if (list == IntPtr.Zero)
                {
                    return result;
                }

                try
                {
                    int count = NativeMethods.libvlc_media_list_count(list);
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr item = NativeMethods.libvlc_media_list_item_at_index(list, i);
                        if (item == IntPtr.Zero)
                        {
                            continue;
                        }

                        try
                        {
                            CdTrack track = new CdTrack();
                            track.Number = i + 1;
                            track.Title = ReadMeta(item, NativeMethods.MetaTitle);
                            track.Artist = ReadMeta(item, NativeMethods.MetaArtist);
                            track.Album = ReadMeta(item, NativeMethods.MetaAlbum);
                            track.DurationMs = NativeMethods.libvlc_media_get_duration(item);
                            result.Add(track);
                        }
                        finally
                        {
                            NativeMethods.libvlc_media_release(item);
                        }
                    }
                }
                finally
                {
                    NativeMethods.libvlc_media_list_release(list);
                }
            }
            finally
            {
                if (scanner != IntPtr.Zero)
                {
                    NativeMethods.libvlc_media_player_release(scanner);
                }
                NativeMethods.libvlc_media_release(media);
            }

            return result;
        }

        /// <summary>libvlc_media_get_meta の戻り値は自分で解放する必要がある。</summary>
        private static string ReadMeta(IntPtr media, int metaType)
        {
            IntPtr p = NativeMethods.libvlc_media_get_meta(media, metaType);
            if (p == IntPtr.Zero)
            {
                return "";
            }

            try
            {
                int len = 0;
                while (Marshal.ReadByte(p, len) != 0)
                {
                    len++;
                }

                byte[] buffer = new byte[len];
                Marshal.Copy(p, buffer, 0, len);
                return System.Text.Encoding.UTF8.GetString(buffer).Trim();
            }
            finally
            {
                NativeMethods.libvlc_free(p);
            }
        }

        public void Play()
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_play(_player);
            }
        }

        public void Pause()
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_set_pause(_player, 1);
            }
        }

        public void TogglePause()
        {
            if (!HasPlayer)
            {
                return;
            }

            if (NativeMethods.libvlc_media_player_is_playing(_player) != 0)
            {
                NativeMethods.libvlc_media_player_set_pause(_player, 1);
            }
            else
            {
                NativeMethods.libvlc_media_player_play(_player);
            }
        }

        public void Stop()
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_stop(_player);
            }
        }

        public bool IsPlaying
        {
            get { return HasPlayer && NativeMethods.libvlc_media_player_is_playing(_player) != 0; }
        }

        public bool IsSeekable
        {
            get { return HasPlayer && NativeMethods.libvlc_media_player_is_seekable(_player) != 0; }
        }

        public long TimeMilliseconds
        {
            get
            {
                return HasPlayer ? NativeMethods.libvlc_media_player_get_time(_player) : 0;
            }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_media_player_set_time(_player, value);
                }
            }
        }

        public long LengthMilliseconds
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_length(_player) : 0; }
        }

        public float Position
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_position(_player) : 0f; }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_media_player_set_position(_player, value);
                }
            }
        }

        public NativeMethods.VlcState State
        {
            get
            {
                return HasPlayer
                    ? (NativeMethods.VlcState)NativeMethods.libvlc_media_player_get_state(_player)
                    : NativeMethods.VlcState.NothingSpecial;
            }
        }

        public int Title
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_title(_player) : -1; }
        }

        public int TitleCount
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_title_count(_player) : -1; }
        }

        public void SetTitle(int title)
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_set_title(_player, title);
            }
        }

        public int Chapter
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_chapter(_player) : -1; }
        }

        public int ChapterCount
        {
            get { return HasPlayer ? NativeMethods.libvlc_media_player_get_chapter_count(_player) : -1; }
        }

        public void NextChapter()
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_next_chapter(_player);
            }
        }

        public void PreviousChapter()
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_previous_chapter(_player);
            }
        }

        public void Navigate(NativeMethods.NavigateMode mode)
        {
            if (HasPlayer)
            {
                NativeMethods.libvlc_media_player_navigate(_player, (uint)mode);
            }
        }

        public int Volume
        {
            get { return HasPlayer ? NativeMethods.libvlc_audio_get_volume(_player) : -1; }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_audio_set_volume(_player, value);
                }
            }
        }

        public bool Muted
        {
            get { return HasPlayer && NativeMethods.libvlc_audio_get_mute(_player) != 0; }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_audio_set_mute(_player, value ? 1 : 0);
                }
            }
        }

        public int AudioTrack
        {
            get { return HasPlayer ? NativeMethods.libvlc_audio_get_track(_player) : -1; }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_audio_set_track(_player, value);
                }
            }
        }

        public int SubtitleTrack
        {
            get { return HasPlayer ? NativeMethods.libvlc_video_get_spu(_player) : -1; }
            set
            {
                if (HasPlayer)
                {
                    NativeMethods.libvlc_video_set_spu(_player, value);
                }
            }
        }

        /// <summary>音声トラックの一覧を取得する。最初の要素は「無効」を表すことがある。</summary>
        public List<TrackInfo> GetAudioTracks()
        {
            return ReadTrackList(NativeMethods.libvlc_audio_get_track_description(_player));
        }

        /// <summary>字幕トラックの一覧を取得する。-1 は「字幕オフ」。</summary>
        public List<TrackInfo> GetSubtitleTracks()
        {
            return ReadTrackList(NativeMethods.libvlc_video_get_spu_description(_player));
        }

        private static List<TrackInfo> ReadTrackList(IntPtr head)
        {
            List<TrackInfo> result = new List<TrackInfo>();
            if (head == IntPtr.Zero)
            {
                return result;
            }

            try
            {
                IntPtr current = head;
                while (current != IntPtr.Zero)
                {
                    NativeMethods.TrackDescription desc =
                        (NativeMethods.TrackDescription)Marshal.PtrToStructure(
                            current, typeof(NativeMethods.TrackDescription));
                    result.Add(new TrackInfo(desc.Id, PtrToUtf8(desc.Name)));
                    current = desc.Next;
                }
            }
            finally
            {
                NativeMethods.libvlc_track_description_list_release(head);
            }

            return result;
        }

        private static string PtrToUtf8(IntPtr pointer)
        {
            if (pointer == IntPtr.Zero)
            {
                return "";
            }

            int len = 0;
            while (Marshal.ReadByte(pointer, len) != 0)
            {
                len++;
            }

            byte[] buffer = new byte[len];
            Marshal.Copy(pointer, buffer, 0, len);
            return System.Text.Encoding.UTF8.GetString(buffer);
        }

        private bool HasPlayer
        {
            get { return _player != IntPtr.Zero; }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            if (_player != IntPtr.Zero)
            {
                IntPtr manager = NativeMethods.libvlc_media_player_event_manager(_player);
                if (_eventCallback != null)
                {
                    int[] types = new int[]
                    {
                        NativeMethods.EventType.MediaPlayerPlaying,
                        NativeMethods.EventType.MediaPlayerPaused,
                        NativeMethods.EventType.MediaPlayerStopped,
                        NativeMethods.EventType.MediaPlayerEndReached,
                        NativeMethods.EventType.MediaPlayerEncounteredError,
                        NativeMethods.EventType.MediaPlayerTitleChanged,
                        NativeMethods.EventType.MediaPlayerVout,
                        NativeMethods.EventType.MediaPlayerESAdded,
                        NativeMethods.EventType.MediaPlayerESSelected,
                        NativeMethods.EventType.MediaPlayerChapterChanged,
                    };

                    foreach (int type in types)
                    {
                        NativeMethods.libvlc_event_detach(
                            manager, type, _eventCallback,
                            _eventTargetHandle.IsAllocated ? GCHandle.ToIntPtr(_eventTargetHandle) : IntPtr.Zero);
                    }
                }

                NativeMethods.libvlc_media_player_stop(_player);
                NativeMethods.libvlc_media_player_release(_player);
                _player = IntPtr.Zero;
            }

            if (_eventTargetHandle.IsAllocated)
            {
                _eventTargetHandle.Free();
            }

            if (_libvlc != IntPtr.Zero)
            {
                NativeMethods.libvlc_release(_libvlc);
                _libvlc = IntPtr.Zero;
            }
        }
    }
}
