# DVDプレイヤー

Windows 11 で動作するディスク/動画プレイヤーです。
C# (WinForms) で書かれた独自の UI が、再生エンジンとして VideoLAN の
libVLC（LGPL 2.1）を呼び出して再生を行います。

## 対応メディア

| メディア | 対応 | 備考 |
|---|---|---|
| DVD-Video（市販・レンタルDVD） | ✅ | メニュー操作（矢印キー＋Enter / マウスクリック）対応 |
| 音楽CD（CD-DA） | ✅ | 曲名・アーティスト表示、トラック一覧、自動運番 |
| エンハンストCD（おまけデータ入り音楽CD） | ✅ | 音声トラックをTOCから直接検出 |
| 録画ディスク（無暗号化） | ✅ | VRモード / BDAV / AVCHD |
| 無暗号化 Blu-ray（BDMV） | ✅ | 自作BD-R など |
| **コピーワンス録画（CPRM）** | ❌ | 暗号化のため再生不可（警告を表示） |
| **市販のBlu-ray（AACS / BD+）** | ❌ | 暗号化のため再生不可（警告を表示） |
| 音楽・動画ファイル | ✅ | MP3 / WAV / M4A / FLAC / MP4 / MKV / AVI など |

暗号化されたディスクが再生できないのは技術的制約ではなく、CSS 以外の
暗号（AACS・CPRM）を解除する部品をソフトウェアに同梱することが
法的に認められないためです（VLC公式も同様の方針）。

## 機能

- ディスク自動判定（DVD / 音楽CD / 録画ディスク / Blu-ray をメニューに表示）
- DVD メニュー操作: ↑↓←→ + Enter、マウスクリック、
  「DVDメニュー」ボタンでメニューに戻る
- 音楽CD: 曲名・アーティスト取得（CD-TEXT または MusicBrainz）、
  トラック一覧メニュー、1曲終了で自動的に次の曲へ
  ※複数枚組（2枚組ベスト盤など）でも、ディスクID完全一致により
  **正しい枚の曲目**を取得します（アルバム名に「ディスク2」等を併記）
- リピート再生（オフ / 1曲 / 全曲）: CD・音楽ファイルに対応
- タイトル / チャプター（CDではトラック）移動、シークバー、音量・消音
- 音声トラック / 字幕トラック切り替え
- 全画面表示（F11 またはダブルクリック、Esc で解除）
- ドラッグ&ドロップ、コマンドライン引数でのファイル指定

## ビルドと実行

要件: Windows 10/11（64ビット）+ .NET Framework 4.x（標準搭載）+
初回のみインターネット接続。**Visual Studio などの開発ツールは不要**です。

```
git clone https://github.com/<ユーザー名>/<リポジトリ名>.git
cd DvdPlayer
build.cmd
```

（ZIPでダウンロードした場合も、展開した `DvdPlayer` フォルダー内の
`build.cmd` をダブルクリックするだけで構いません）

`build.cmd` は次を自動で行います:

1. 初回のみ: `setup-vlc.ps1` が VideoLAN 公式サーバーから VLC 3.0.24 の
   zip（約 80MB）をダウンロードし、SHA-256 を検証して `bin\vlc` に展開
2. Windows 標準添載の C# コンパイラ（csc.exe）でソースをコンパイル →
   `bin\DvdPlayer.exe` を生成
3. 出来上がった exe を起動

手動で分段実行する場合:

```
powershell -NoProfile -ExecutionPolicy Bypass -File setup-vlc.ps1
build.cmd
```

ソースを修正したら、再度 `build.cmd` を実行するだけで再ビルドできます
（VLC の再ダウンロードは行われません）。

## 使い方

1. ディスクをドライブに入れる
2. 「ファイル > ディスク再生」からドライブを選ぶ
   （種類は自動判定: `[DVD]` `[音楽CD n曲]` `[録画ディスク]` `[Blu-ray]`）
3. DVD メニューは矢印キー + Enter、またはマウスでクリック
4. 音楽CDでは曲名取得後、「トラック一覧」メニューから選曲できる

## 既知の制限

- 市販のBlu-rayとコピーワンス録画は暗号化のため再生できません
  （挿入時に説明を表示します）
- 音楽CDの曲名取得は、CD-TEXT が無いディスクでは MusicBrainz
  （ネットワーク上の曲名データベース）にディスクIDを問い合わせます。
  オフラインの場合は「トラック n」表示になります
- ディスクの回転が始まるまで数秒かかることがあります

## ファイル構成

| ファイル | 内容 |
|---|---|
| `Program.cs` | エントリポイント、DLL 検索パスの設定 |
| `NativeMethods.cs` | libVLC 公開APIへの P/Invoke 定義 |
| `LibVlc.cs` | libVlc ラッパー（生成・再生・後片付け） |
| `CdMetadata.cs` | CD のTOC読み取りと MusicBrainz 照会（曲名取得） |
| `MainForm.cs` | UI（メニュー、映像エリア、コントロールバー） |
| `setup-vlc.ps1` | VLC ランタイムの取得・検証・展開 |
| `build.cmd` | ビルド＋起動 |
| `THIRD_PARTY_NOTICES.md` | クレジットと配布条件 |
| `LICENSE-LGPL-2.1.txt` | libVLC のライセンス本文 |
| `bin\vlc\` | VLC ランタイム（libvlc.dll / plugins / ライセンスファイル）※ビルド時に生成 |

## ライセンスについて

- このアプリ独自部分のコードは自由にご利用ください
- 再生エンジンの libVLC は LGPL 2.1 で配布される VideoLAN の成果物です。
  再配布の条件は `THIRD_PARTY_NOTICES.md` を参照してください
- 「VLC」「VideoLAN」は VideoLAN.org の登録商標です
