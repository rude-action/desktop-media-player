# クレジットとライセンスについて（サードパーティー・ノーティス）

このアプリ（DvdPlayer）は、映像・音声の再生エンジンとして
VideoLAN Association の **libVLC**（および同梱の VLC ランタイム一式）を
使用しています。

## 配布する場合の条件

- `bin\vlc\` フォルダーは VideoLAN が公式配布する VLC 3.0.24（win64 zip）を
  **改変せずそのまま**含めてください。フォルダ内の `COPYING.txt`
  （GPL-2.0）、`AUTHORS.txt`、`THANKS.txt` などのファイルは削除しないで
  ください。
- libVLC 本体は **LGPL 2.1** でライセンスされます。本文は
  `LICENSE-LGPL-2.1.txt` を参照してください。
- 対応するソースコードは VideoLAN が公開しています:
  - バイナリ: https://get.videolan.org/vlc/3.0.24/
  - ソース:   https://get.videolan.org/vlc/3.0.24/vlc-3.0.24.tar.xz
  （本アプリの `setup-vlc.ps1` は上記公式サーバーから取得・SHA-256検証を
  行って配置します）
- 「VLC」「VideoLAN」は VideoLAN Association の登録商標です。
  本アプリの名称には使用していません。

## このアプリ自身のコードについて

`Program.cs` / `NativeMethods.cs` / `LibVlc.cs` / `MainForm.cs` は
libVLC を DLL 境界経由で呼び出す独自実装であり、LGPL の定める
「結合の例外（リンケージ例外）」の適用範囲です。ライセンスは
作者が自由に定めることができます（libVLC 側の公開義務は発生しません）。

## 注意

LGPL 第6条により、本アプリを配布する場合は「libVLC を使用している」旨の
表示（バージョン情報ダイアログ・README に含まれます）と、デバッグ目的の
リバースエンジニアリングを禁止しないことが求められます。
