# OpenFocusBridge

[English](README.md)

Capture Oneで選んだ画像を [OpenFocus](https://openfocus.top/) で深度合成（フォーカススタッキング）し、結果をCapture Oneに取り込むための、Windows用のCapture Oneプラグインです。

Capture Oneが選んだ画像を16bit TIFFで書き出し、OpenFocusBridgeの画面で方式などを選んで合成すると、合成結果が元の画像と同じコレクションに取り込まれます。

## 動作を確認した環境と保証の範囲

作者が自分の環境で使うために作ったものです。次の環境で動作を確認しています。

| | 版 |
|---|---|
| Windows | Windows 11 Pro（x64） |
| Capture One | 16.9.2.3976（カタログで確認。セッションは未確認） |
| OpenFocus | デスクトップ版 2.1.7 |
| .NET | .NET 10 Desktop Runtime（x64） |

**これ以外の環境・版での動作は保証しません。** Capture OneやOpenFocusの更新で動かなくなることがあります。不具合の報告は歓迎しますが、対応を約束するものではありません。使用は自己責任でお願いします。

## 必要なもの（別途用意してください）

このプラグインには、次のものは含まれていません。

1. **Capture One**（プラグインが使える版。Windows版）
2. **OpenFocus のデスクトップ版**：<https://openfocus.top/#download> から入手してインストールしてください。既定の場所は `C:\Program Files\OpenFocus\OpenFocus.exe` です。
3. **.NET 10 Desktop Runtime（x64）**：<https://dotnet.microsoft.com/download/dotnet/10.0> の「.NET Desktop Runtime」の「Windows x64」をインストールしてください。入っていないと、合成の画面が開きません（Windowsが.NETのインストールを求めるメッセージを出します）。

## 導入

1. `OpenFocusBridge-<版>.coplugin` をダウンロードします。
2. （任意）SHA256を確かめます。PowerShellで `Get-FileHash .\OpenFocusBridge-<版>.coplugin` を実行し、`.sha256` ファイルの値と同じか比べます。
3. Capture Oneの［編集］→［環境設定］→［プラグイン］で［＋］を押し、`.coplugin` ファイルを選びます。
4. 一覧に「OpenFocusBridge」が出て、有効になっていることを確かめます。

`.coplugin` はダブルクリックでは導入されません。上の手順で入れてください。手でプラグインフォルダーへコピーする方法は用意していません。

## 使い方

1. Capture Oneで、ピント位置を変えて撮った画像を2枚以上選びます。
2. 編集のメニュー（Edit With）から「OpenFocusで深度合成（OpenFocusBridge）」を選びます。
3. Capture Oneの書き出し設定（既定は16bit TIFF・100%）で書き出され、OpenFocusBridgeの画面が開きます。
4. 設定を選んで［OpenFocusで合成］を押します。

| 項目 | 内容 |
|---|---|
| 方式 | OpenFocus A / B（深度マップ）/ C（ピラミッド）。OpenFocusの `-m` |
| 位置合わせ | なし / ECC（既定）/ ホモグラフィ / ECC＋ホモグラフィ / OpenFocus。OpenFocusの `-a` |
| 保存形式 | TIFF / PNG / JPEG / BMP / WebP |
| 保存先 | フォルダーはCapture Oneが指定した場所（元の画像のフォルダー）。ファイル名は変えられます。拡張子を省くと保存形式の拡張子を付けます |
| 終了時に中間ファイルを削除 | ON：合成結果だけをCapture Oneに取り込みます。OFF：Capture Oneが書き出した中間ファイル（TIFF）も取り込みます |

- 合成が終わると画面が閉じ、合成結果がCapture Oneに取り込まれます。［キャンセル］で閉じると何も取り込みません。
- 方式などの選択、画面の位置・大きさ、一覧の列幅は次回に引き継ぎます。

### OpenFocusの場所

OpenFocusが既定の場所にないときは、画面が開いたときに案内が出ます。OpenFocusをインストールした場所の `OpenFocus.exe` を選んでください。インストールしていない場合は、先にOpenFocusをインストールしてください。後から［設定］→［OpenFocusの場所］でも変えられます。

### 言語

［設定］→［言語 / Language］で日本語と英語を切り替えられます。最初はWindowsの表示言語に合わせます（日本語以外は英語）。Capture Oneのメニューの項目名は、Capture Oneを再起動すると切り替わります。

## 更新と削除

- 更新：新しい `.coplugin` を同じ手順で入れます。うまくいかないときは、［環境設定］→［プラグイン］で古い版を削除し、Capture Oneを再起動してから入れてください（Capture Oneの起動中はプラグインのファイルが使用中のため）。
- 削除：［環境設定］→［プラグイン］で削除します。
- 設定は `%LOCALAPPDATA%\OpenFocusBridge\settings.json` に保存されます。プラグインを削除しても残るので、不要なら手で消してください。

## 困ったとき

このプラグインとOpenFocusBridge.exeには**デジタル署名がありません**。環境によっては次のような問題が起きることがあります。

| 症状 | 対処 |
|---|---|
| ダウンロードしたファイルがブロックされる | エクスプローラーでファイルを右クリック→［プロパティ］→［全般］の下の「許可する」（ブロックの解除）にチェックを入れて［OK］。PowerShellなら `Unblock-File .\OpenFocusBridge-<版>.coplugin` |
| ブラウザーが「一般的にダウンロードされていない」などと警告する | ダウンロードの一覧から［保存］（［詳細表示］→［保持する］）を選びます。心配な場合はSHA256を確かめてください |
| メニューを選んでも何も起きない・「起動できません」と出る | Windows 11の**スマート アプリ コントロール**が有効だと、署名のないプログラムは実行が止められます（［Windows セキュリティ］→［アプリとブラウザー コントロール］で状態を確認できます）。この場合はこのプラグインを使えません。このためだけに無効にすることはおすすめしません |
| ウイルス対策ソフトが検出・隔離する | 署名のない新しいプログラムは誤って検出されることがあります。ご自身の判断で除外に加えるか、使用をやめてください |
| 合成の画面が開かず、.NETのインストールを求められる | .NET 10 Desktop Runtime（x64）をインストールしてください（「必要なもの」） |
| 「OpenFocusが見つかりません」 | 「OpenFocusの場所」を参照 |
| 合成に失敗する | エラーの画面にOpenFocusの出力の最後の部分が出ます。OpenFocusを単体で起動して動くかも確かめてください |

- プラグインのログ：`%LOCALAPPDATA%\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log`
- 合成中、書き出された画像と同じフォルダー（Capture Oneの一時フォルダー）に隠しフォルダー `.OpenFocusBridge-…` を作業用に作り、終わると消します（中身は画像へのハードリンクで、画像そのものは消えません）。

## ライセンス

未定です。
