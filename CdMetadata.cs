using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DvdPlayer
{
    /// <summary>CDのTOC（ディスク目次）の生データ。</summary>
    internal sealed class CdToc
    {
        public int FirstTrack;        // TOC の先頭トラック番号（ふつう1）
        public int TrackCount;        // トラック総数（データトラック含む）
        public int[] TrackNumbers;    // 各エントリのトラック番号（+末尾にリードアウト）
        public bool[] IsData;         // 各トラックがデータか
        public long[] RawSectors;     // 各エントリの開始セクタ（リードイン150を含む生のMSF値）
        public int FirstAudioTrack;   // 先頭の音声トラック番号
        public int AudioCount;        // 音声トラック数
        public int[] LengthsMs;       // 音声トラックの長さ（ミリ秒）

        /// <summary>リードアウト相当のセクタ位置（配列末尾要素）。</summary>
        public long LeadOutRawSector
        {
            get { return RawSectors[TrackCount]; }
        }
    }

    /// <summary>MusicBrainz から取得したディスク単位のメタデータ。</summary>
    internal sealed class CdMeta
    {
        public string Album = "";
        public int DiscPosition;      // 何枚目のディスクか（1始まり）
        public int DiscCount;         // このリリースのディスク数
        public List<string> Titles = new List<string>();
        public List<string> Artists = new List<string>();

        public string AlbumDisplay
        {
            get
            {
                if (DiscCount > 1)
                {
                    return Album + "（ディスク" + DiscPosition + "）";
                }
                return Album;
            }
        }
    }

    /// <summary>
    /// CDのTOC読み取りと MusicBrainz 照会。
    /// VLC 本体は「常にリリースの1枚目のトラック一覧を採用する」実装
    /// （musicbrainz.c: we always use first media）のため、複数枚組の
    /// 2枚目以降で1枚目の曲名が表示される問題がある。ここではディスクIDが
    /// 完全一致したメディアを自分で選ぶことで正しい枚の情報を得る。
    /// </summary>
    internal static class CdMetadata
    {
        /// <summary>ドライブに IOCTL_CDROM_READ_TOC で問い合わせてTOCを読む。</summary>
        public static CdToc ReadToc(string driveRoot)
        {
            try
            {
                string letter = driveRoot.Substring(0, 1);
                IntPtr device = NativeMethods.CreateFileW("\\\\.\\" + letter + ":",
                    NativeMethods.GenericRead,
                    NativeMethods.FileShareRead | NativeMethods.FileShareWrite,
                    IntPtr.Zero, NativeMethods.OpenExisting, 0, IntPtr.Zero);
                if (device == (IntPtr)(-1) || device == IntPtr.Zero)
                {
                    return null;
                }

                try
                {
                    byte[] toc = new byte[4 + 100 * 8];
                    uint returned;
                    if (!NativeMethods.DeviceIoControl(device, NativeMethods.IoctlCdromReadToc,
                        IntPtr.Zero, 0, toc, (uint)toc.Length, out returned, IntPtr.Zero))
                    {
                        return null;
                    }

                    // エントリ: トラック first..last ＋ リードアウト(0xAA)
                    int entries = (int)((returned - 4) / 8);
                    if (entries < 2)
                    {
                        return null;
                    }

                    CdToc result = new CdToc();
                    result.FirstTrack = toc[2];
                    result.TrackCount = entries - 1;   // 最後のエントリはリードアウト
                    result.TrackNumbers = new int[entries];
                    result.IsData = new bool[entries];
                    result.RawSectors = new long[entries];

                    for (int e = 0; e < entries; e++)
                    {
                        int bi = 4 + e * 8;
                        result.TrackNumbers[e] = toc[bi + 2];
                        int control = toc[bi + 1] & 0x0F;
                        result.IsData[e] = (control & 0x04) != 0 && toc[bi + 2] != 0xAA;
                        int minutes = toc[bi + 5];
                        int seconds = toc[bi + 6];
                        int frames = toc[bi + 7];
                        // リードイン150セクタを含む生の位置（libdiscid と同じ基数）
                        result.RawSectors[e] = (minutes * 4500L) + (seconds * 75L) + frames;
                    }

                    // 音声トラックの範囲と長さ
                    List<int> lengths = new List<int>();
                    int firstAudio = 0;
                    int audioCount = 0;
                    for (int e = 0; e < result.TrackCount; e++)
                    {
                        if (result.IsData[e])
                        {
                            continue;
                        }
                        audioCount++;
                        if (firstAudio == 0)
                        {
                            firstAudio = result.TrackNumbers[e];
                        }
                        long ms = (result.RawSectors[e + 1] - result.RawSectors[e]) * 1000 / 75;
                        lengths.Add((int)ms);
                    }

                    result.FirstAudioTrack = firstAudio;
                    result.AudioCount = audioCount;
                    result.LengthsMs = lengths.ToArray();
                    return result;
                }
                finally
                {
                    NativeMethods.CloseHandle(device);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// MusicBrainz DiscID（libdiscid/VLC 互換）を計算する。
        /// 形式: first(2桁16進) last(2桁) リードアウト(8桁) トラックオフセット99個(8桁)
        /// を SHA-1 し、Base64 の + / = を . _ - に置き換える。
        /// </summary>
        public static string ComputeDiscId(CdToc toc)
        {
            if (toc == null || toc.AudioCount < 1)
            {
                return null;
            }

            int first = toc.FirstAudioTrack;
            int total = toc.AudioCount;
            int last = first + total - 1;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("{0:X2}", first);
            sb.AppendFormat("{0:X2}", last);

            // リードアウト位置。データトラックが後続するマルチセッション盤では
            // 音声最終トラックの次のエントリから XA プリギャップ(11400セクタ)を
            // 引いた位置を使う（VLC/libdiscid と同じ扱い）。
            long leadOut;
            if (toc.TrackCount > total)
            {
                leadOut = toc.RawSectors[total] - 11400;
            }
            else
            {
                leadOut = toc.RawSectors[toc.TrackCount];
            }
            sb.AppendFormat("{0:X8}", leadOut);

            for (int i = 0; i < total; i++)
            {
                sb.AppendFormat("{0:X8}", toc.RawSectors[i]);
            }

            // 残りを 0 詰め（リードアウト相当スロットは飛ばす）
            for (int i = total; i < 100; i++)
            {
                if (i == toc.TrackCount)
                {
                    continue;
                }
                sb.Append("00000000");
            }

            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.ASCII.GetBytes(sb.ToString()));
                string b64 = Convert.ToBase64String(hash);
                StringBuilder outB = new StringBuilder();
                foreach (char c in b64)
                {
                    if (c == '+') outB.Append('.');
                    else if (c == '/') outB.Append('_');
                    else if (c == '=') outB.Append('-');
                    else outB.Append(c);
                }
                return outB.ToString();
            }
        }

        /// <summary>
        /// MusicBrainz に問い合わせる。まずディスクIDで直接検索し、
        /// 失敗したら TOC 検索（discid/-?toc=）でリリースを探し、その中から
        /// ディスクIDが完全一致するメディアを選ぶ。
        /// 戻り値の null は「見つからない／通信失敗」。
        /// ※MusicBrainz は匿名アクセスを1 req/秒に制限しており、超えると
        ///  「server is currently busy」を HTTP 200 で返すため再試行する。
        /// </summary>
        public static CdMeta LookupMusicBrainz(string discId, CdToc toc)
        {
            if (string.IsNullOrEmpty(discId))
            {
                return null;
            }

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                // 1) ディスクID直接検索（busy 時は間隔を空けて再試行）
                string json = GetJsonWithRetry(
                    "https://musicbrainz.org/ws/2/discid/" + discId +
                    "?fmt=json&inc=recordings+artist-credits+release-groups&cdstubs=no");
                CdMeta meta = ParseReleases(json, discId);
                if (meta != null)
                {
                    return meta;
                }

                // 2) TOC 検索フォールバック: リリースを探し、その中から
                //    自分のディスクIDと一致するメディアを選ぶ
                if (toc != null)
                {
                    json = GetJsonWithRetry(
                        "https://musicbrainz.org/ws/2/discid/-?fmt=json" +
                        "&inc=recordings+artist-credits+release-groups&cdstubs=no&toc=" +
                        BuildTocQuery(toc));
                    return ParseReleases(json, discId);
                }

                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>テスト用: 解析処理だけを単体実行する。</summary>
        public static CdMeta ParseForTest(string json, string discId)
        {
            return ParseReleases(json, discId);
        }

        /// <summary>MusicBrainz の toc= クエリ文字列を作る。</summary>
        private static string BuildTocQuery(CdToc toc)
        {
            int first = toc.FirstAudioTrack;
            int total = toc.AudioCount;
            StringBuilder sb = new StringBuilder();
            sb.Append(first);
            sb.Append('+').Append(first + total - 1);
            sb.Append('+').Append(toc.TrackCount > total
                ? toc.RawSectors[total] - 11400
                : toc.RawSectors[toc.TrackCount]);
            for (int i = 0; i < total; i++)
            {
                sb.Append('+').Append(toc.RawSectors[i]);
            }
            return sb.ToString();
        }

        /// <summary>
        /// busy（レート制限）応答なら待って再試行する。
        /// MusicBrainz は制限時 HTTP 200/503 のどちらでも busy 本文を返す。
        /// </summary>
        private static string GetJsonWithRetry(string url)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (attempt > 0)
                {
                    System.Threading.Thread.Sleep(1500);
                }

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = "DvdPlayer/1.0 ( https://github.com/dvd-player )";
                request.Timeout = 10000;
                request.ReadWriteTimeout = 10000;

                try
                {
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (StreamReader reader = new StreamReader(
                        response.GetResponseStream(), Encoding.UTF8))
                    {
                        string json = reader.ReadToEnd();
                        if (json.IndexOf("currently busy", StringComparison.Ordinal) < 0)
                        {
                            return json;
                        }
                        // busy → 再試行
                    }
                }
                catch (WebException ex)
                {
                    // 503 等でも本文が読める場合は読む。busy なら再試行。
                    string body = null;
                    try
                    {
                        using (HttpWebResponse response = ex.Response as HttpWebResponse)
                        using (StreamReader reader = new StreamReader(
                            response.GetResponseStream(), Encoding.UTF8))
                        {
                            body = reader.ReadToEnd();
                        }
                    }
                    catch (Exception)
                    {
                    }

                    if (body != null && body.IndexOf("currently busy", StringComparison.Ordinal) >= 0)
                    {
                        continue;
                    }

                    // 404（未登録）等はそのまま解析に渡す（結果は null になる）
                    return body;
                }
            }
            return null;
        }

        /// <summary>MusicBrainz の discid 応答 JSON を解析する。</summary>
        private static CdMeta ParseReleases(string json, string discId)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> root =
                    (Dictionary<string, object>)serializer.DeserializeObject(json);

                object releasesObj;
                if (root == null || !root.TryGetValue("releases", out releasesObj))
                {
                    return null;
                }

                object[] releases = GetArray(releasesObj);
                if (releases == null || releases.Length == 0)
                {
                    return null;
                }

                foreach (object relObj in releases)
                {
                    Dictionary<string, object> release = relObj as Dictionary<string, object>;
                    if (release == null)
                    {
                        continue;
                    }

                    object[] media = GetArray(release, "media");
                    if (media == null || media.Length == 0)
                    {
                        continue;
                    }

                    // ディスクIDが一致するメディアを探す（VLCとの最大の違い）
                    Dictionary<string, object> selected = null;
                    int position = 1;
                    for (int m = 0; m < media.Length; m++)
                    {
                        Dictionary<string, object> medium =
                            media[m] as Dictionary<string, object>;
                        if (medium == null)
                        {
                            continue;
                        }

                        object[] discs = GetArray(medium, "discs");
                        if (discs == null)
                        {
                            continue;
                        }
                        foreach (object d in discs)
                        {
                            Dictionary<string, object> disc = d as Dictionary<string, object>;
                            object idObj;
                            if (disc != null && disc.TryGetValue("id", out idObj) &&
                                string.Equals(idObj as string, discId, StringComparison.Ordinal))
                            {
                                selected = medium;
                                position = GetInt(medium, "position", m + 1);
                                break;
                            }
                        }
                        if (selected != null)
                        {
                            break;
                        }
                    }

                    // 一致が無い場合は最初のメディア（単枚のリリースなど）
                    if (selected == null)
                    {
                        selected = media[0] as Dictionary<string, object>;
                        position = GetInt(selected, "position", 1);
                    }

                    CdMeta meta = new CdMeta();
                    meta.Album = GetString(release, "title");
                    meta.DiscPosition = position;
                    meta.DiscCount = media.Length;

                    object[] tracks = GetArray(selected, "tracks");
                    if (tracks == null || tracks.Length == 0)
                    {
                        continue;
                    }

                    foreach (object t in tracks)
                    {
                        Dictionary<string, object> track = t as Dictionary<string, object>;
                        if (track == null)
                        {
                            continue;
                        }

                        string title = GetString(track, "title");

                        string artist = ReadArtist(track);
                        if (string.IsNullOrEmpty(artist))
                        {
                            Dictionary<string, object> recording = GetDict(track, "recording");
                            if (recording != null)
                            {
                                if (string.IsNullOrEmpty(title))
                                {
                                    title = GetString(recording, "title");
                                }
                                artist = ReadArtist(recording);
                            }
                        }

                        meta.Titles.Add(title ?? "");
                        meta.Artists.Add(artist);
                    }

                    return meta;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        private static string ReadArtist(Dictionary<string, object> node)
        {
            try
            {
                object[] credits = GetArray(node, "artist-credit");
                if (credits != null)
                {
                    foreach (object c in credits)
                    {
                        Dictionary<string, object> credit = c as Dictionary<string, object>;
                        if (credit == null)
                        {
                            continue; // join句（" feat. " 等の文字列）を飛ばす
                        }

                        // artist-credit 直下の name（MBの通常形）
                        string name = GetString(credit, "name");
                        if (!string.IsNullOrEmpty(name))
                        {
                            return name;
                        }

                        // 入れ子の artist.name の場合
                        Dictionary<string, object> artist = GetDict(credit, "artist");
                        if (artist != null)
                        {
                            name = GetString(artist, "name");
                            if (!string.IsNullOrEmpty(name))
                            {
                                return name;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return "";
        }

        /// <summary>
        /// JavaScriptSerializer は配列を object[] または ArrayList で返す
        /// ため、両方を受け入れて object[] に正規化する。
        /// </summary>
        private static object[] GetArray(Dictionary<string, object> node, string key)
        {
            object value;
            if (node != null && node.TryGetValue(key, out value))
            {
                return NormalizeArray(value);
            }
            return null;
        }

        private static object[] GetArray(object value)
        {
            return NormalizeArray(value);
        }

        private static object[] NormalizeArray(object value)
        {
            if (value is object[])
            {
                return (object[])value;
            }
            if (value is ArrayList)
            {
                return ((ArrayList)value).ToArray();
            }
            return null;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> node, string key)
        {
            object value;
            if (node != null && node.TryGetValue(key, out value))
            {
                return value as Dictionary<string, object>;
            }
            return null;
        }

        private static string GetString(Dictionary<string, object> node, string key)
        {
            object value;
            if (node != null && node.TryGetValue(key, out value) && value is string)
            {
                return (string)value;
            }
            return "";
        }

        private static int GetInt(Dictionary<string, object> node, string key, int fallback)
        {
            object value;
            if (node != null && node.TryGetValue(key, out value) && value is int)
            {
                return (int)value;
            }
            return fallback;
        }
    }
}
