using System;
using System.Runtime.InteropServices;

namespace DvdPlayer
{
    /// <summary>
    /// libVLC 3.0 の公開APIへの P/Invoke 定義。
    /// 関数シグネチャは VideoLAN 公式ヘッダ (libvlc*.h) に基づく。
    /// </summary>
    internal static class NativeMethods
    {
        internal const string LibVlc = "libvlc.dll";
        internal const string Kernel32 = "kernel32.dll";

        // ----- DLL 検索パス（bin\vlc を最初に設定するため） -----
        [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetDllDirectoryW(string lpPathName);

        // ----- CD の TOC（ディスク目次）読み取り -----
        // エンハンストCD（音楽+データのマルチセッション）では .cda ファイルが
        // 見えないため、ドライブに直接 TOC を問い合わせて音声トラックを数える。
        [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateFileW(string fileName, uint desiredAccess,
            uint shareMode, IntPtr securityAttributes, uint creationDisposition,
            uint flagsAndAttributes, IntPtr templateFile);

        [DllImport(Kernel32, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControl(IntPtr device, uint ioControlCode,
            IntPtr inBuffer, uint inBufferSize, byte[] outBuffer, uint outBufferSize,
            out uint bytesReturned, IntPtr overlapped);

        [DllImport(Kernel32, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseHandle(IntPtr handle);

        internal const uint GenericRead = 0x80000000;
        internal const uint FileShareRead = 0x00000001;
        internal const uint FileShareWrite = 0x00000002;
        internal const uint OpenExisting = 3;
        internal const uint IoctlCdromReadToc = 0x00024000;

        // ----- インスタンス管理 -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_new(int argc, string[] argv);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_release(IntPtr instance);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.CustomMarshaler,
            MarshalTypeRef = typeof(AnsiStringMarshaler))]
        internal static extern string libvlc_get_version();

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_free(IntPtr ptr);

        // ----- メディア -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        internal static extern IntPtr libvlc_media_new_path(IntPtr instance, string path);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        internal static extern IntPtr libvlc_media_new_location(IntPtr instance, string mrl);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        internal static extern void libvlc_media_add_option(IntPtr media, string options);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_release(IntPtr media);

        // ----- メディアの解析・メタデータ -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_parse_with_options(
            IntPtr media, int parseFlag, int timeoutMs);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_get_parsed_status(IntPtr media);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_subitems(IntPtr media);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern long libvlc_media_get_duration(IntPtr media);

        /// <summary>libvlc_media_get_meta の戻り値は呼び出し側で libvlc_free する。</summary>
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_get_meta(IntPtr media, int metaType);

        // libvlc_meta_t
        internal const int MetaTitle = 0;
        internal const int MetaArtist = 1;
        internal const int MetaAlbum = 4;
        internal const int MetaTrackNumber = 5;

        // libvlc_media_parse_flag_t の組み合わせ
        internal const int ParseNetwork = 0x01;
        internal const int ParseFetchLocal = 0x02;
        internal const int ParseFetchNetwork = 0x04;

        // ----- メディアリスト -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_list_count(IntPtr list);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_list_item_at_index(IntPtr list, int index);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_list_release(IntPtr list);

        // ----- メディアプレイヤー -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_player_new(IntPtr instance);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_player_new_from_media(IntPtr media);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_release(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_media(IntPtr player, IntPtr media);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_player_get_media(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_play(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_pause(IntPtr player, int doPause);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_stop(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_is_playing(IntPtr player);

        // 映像の埋め込み先ウィンドウ
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_hwnd(IntPtr player, IntPtr drawable);

        // 再生位置・長さ
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern long libvlc_media_player_get_time(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_time(IntPtr player, long time);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern long libvlc_media_player_get_length(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float libvlc_media_player_get_position(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_position(IntPtr player, float position);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_is_seekable(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_get_state(IntPtr player);

        // タイトル（DVD の「映像タイトル」単位）
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_get_title(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_get_title_count(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_title(IntPtr player, int title);

        // チャプター
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_get_chapter(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_media_player_get_chapter_count(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_next_chapter(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_previous_chapter(IntPtr player);

        // DVD メニュー操作（0=決定 1=上 2=下 3=左 4=右 5=メニュー）
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_navigate(IntPtr player, uint navigate);

        // 入力イベントの横取りを防ぐ（アプリ側でキーを処理する）
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_video_set_key_input(IntPtr player, uint on);

        // マウス入力は有効にする（DVD メニューのボタンをクリック可能にする）
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_video_set_mouse_input(IntPtr player, uint on);

        // 映像タイトル（marquee）を表示しない
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_media_player_set_video_title_display(
            IntPtr player, int position, uint timeout);

        // ----- 音声 -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_audio_get_volume(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_audio_set_volume(IntPtr player, int volume);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_audio_get_mute(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_audio_set_mute(IntPtr player, int status);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_audio_get_track(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_audio_set_track(IntPtr player, int track);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_audio_get_track_description(IntPtr player);

        // ----- 字幕 -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_video_get_spu(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_video_set_spu(IntPtr player, int spu);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_video_get_spu_description(IntPtr player);

        // ----- トラック一覧の解放 -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_track_description_list_release(IntPtr description);

        // ----- イベント -----
        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr libvlc_media_player_event_manager(IntPtr player);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int libvlc_event_attach(IntPtr manager, int eventType,
            VlcEventCallback callback, IntPtr userData);

        [DllImport(LibVlc, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void libvlc_event_detach(IntPtr manager, int eventType,
            VlcEventCallback callback, IntPtr userData);

        internal delegate void VlcEventCallback(IntPtr evt, IntPtr userData);

        /// <summary>libvlc_event_e の値（libvlc_events.h 準拠）</summary>
        internal static class EventType
        {
            internal const int MediaPlayerPlaying = 0x100 + 4;
            internal const int MediaPlayerPaused = 0x100 + 5;
            internal const int MediaPlayerStopped = 0x100 + 6;
            internal const int MediaPlayerEndReached = 0x100 + 9;
            internal const int MediaPlayerEncounteredError = 0x100 + 10;
            internal const int MediaPlayerTimeChanged = 0x100 + 11;
            internal const int MediaPlayerTitleChanged = 0x100 + 14;
            internal const int MediaPlayerVout = 0x100 + 17;
            internal const int MediaPlayerESAdded = 0x100 + 19;
            internal const int MediaPlayerESSelected = 0x100 + 21;
            internal const int MediaPlayerChapterChanged = 0x100 + 28;
        }

        /// <summary>libvlc_state_t</summary>
        internal enum VlcState
        {
            NothingSpecial = 0,
            Opening = 1,
            Buffering = 2,
            Playing = 3,
            Paused = 4,
            Stopped = 5,
            Ended = 6,
            Error = 7,
        }

        /// <summary>DVD メニュー操作の種類（libvlc_media_player_navigate 引数）</summary>
        internal enum NavigateMode : uint
        {
            Activate = 0,
            Up = 1,
            Down = 2,
            Left = 3,
            Right = 4,
            Popup = 5,
        }

        /// <summary>libvlc_track_description_t（リンクリスト）</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct TrackDescription
        {
            public int Id;
            public IntPtr Name;          // char* (UTF-8)
            public IntPtr Next;          // 次の要素
        }

        /// <summary>libvlc_position_disable（marquee 非表示に使用）</summary>
        internal const int PositionDisable = -1;
    }

    /// <summary>
    /// const char* 戻り値を UTF-8 として string へ変換するマーシャラー。
    /// libvlc の文字列はすべて UTF-8。
    /// </summary>
    internal class AnsiStringMarshaler : ICustomMarshaler
    {
        private static readonly AnsiStringMarshaler Instance = new AnsiStringMarshaler();

        public static ICustomMarshaler GetInstance(string cookie)
        {
            return Instance;
        }

        public void CleanUpManagedData(object managedObj)
        {
        }

        public void CleanUpNativeData(IntPtr pNativeData)
        {
            // libvlc_get_version() の戻り値は静的バッファー（解放不要）なので
            // ここでは解放しない。解放してしまうとヒープ破壊でクラッシュする。
        }

        public int GetNativeDataSize()
        {
            return -1;
        }

        public IntPtr MarshalManagedToNative(object managedObj)
        {
            throw new NotSupportedException();
        }

        public object MarshalNativeToManaged(IntPtr pNativeData)
        {
            if (pNativeData == IntPtr.Zero)
            {
                return null;
            }

            int len = 0;
            while (Marshal.ReadByte(pNativeData, len) != 0)
            {
                len++;
            }

            byte[] buffer = new byte[len];
            Marshal.Copy(pNativeData, buffer, 0, len);
            return System.Text.Encoding.UTF8.GetString(buffer);
        }
    }
}
