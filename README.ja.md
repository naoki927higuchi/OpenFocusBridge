# OpenFocusBridge

[English](README.md)

> この日本語版が正本です。英語版（README.md）は公式の翻訳で、内容が食い違う場合は日本語版に従います。

Capture Oneで選んだ画像を [OpenFocus](https://openfocus.top/) で深度合成（フォーカススタッキング）し、結果をCapture Oneに取り込むための、Windows用のCapture Oneプラグインです。

Capture Oneが選んだ画像を16bit TIFFで書き出し、OpenFocusBridgeの画面で方式などを選んで合成すると、合成結果が元の画像と同じコレクションに取り込まれます。

## 動作確認環境と保証・サポートの範囲

作者が自分の環境で使うために作ったものです。動作を確認したのは次の環境だけです。

| | 版 |
|---|---|
| Windows | Windows 11 Pro（x64） |
| Capture One | 16.9.2.3976（カタログで確認。セッションは未確認） |
| OpenFocus | デスクトップ版 2.1.7 |
| .NET | .NET 10 Desktop Runtime（x64） |

- **上記以外の版や、将来の版での動作は保証しません。** Capture OneやOpenFocusの更新で動かなくなることがあります。
- 作者は、不具合の修正、新しい版への対応、質問への回答の義務を負いません。不具合の報告は歓迎しますが、対応を約束するものではありません。
- 使用は自己責任でお願いします（[ライセンス](#ライセンス)のとおり無保証です）。

## 必要なもの（別途用意してください）

このプラグインには、次のものは含まれていません。

1. **Capture One**（プラグインが使える版。Windows版）
2. **OpenFocus のデスクトップ版**：<https://openfocus.top/#download> から入手してインストールしてください。既定の場所は `C:\Program Files\OpenFocus\OpenFocus.exe` です。
3. **.NET 10 Desktop Runtime（x64）**：<https://dotnet.microsoft.com/download/dotnet/10.0> の「.NET Desktop Runtime」の「Windows x64」をインストールしてください。入っていないと、合成の画面が開きません（Windowsが.NETのインストールを求めるメッセージを出します）。

## 導入

1. `OpenFocusBridge-<版>.coplugin` をダウンロードします（[Distribution](Distribution/README.ja.md)）。
2. （任意）SHA256を確かめます。PowerShellで `Get-FileHash .\OpenFocusBridge-<版>.coplugin` を実行し、`.sha256` ファイルの値と同じか比べます。
3. Capture Oneの［編集］→［環境設定］→［プラグイン］で［＋］を押し、`.coplugin` ファイルを選びます。
4. 一覧に「OpenFocusBridge」が出て、有効になっていることを確かめます。

`.coplugin` はダブルクリックでは導入されません。上の手順で入れてください。手でプラグインフォルダーへコピーする方法は用意していません。

## 使い方

1. Capture Oneで、ピント位置を変えて撮った画像を2枚以上選びます。
2. ［イメージ］→［開く方法］（Edit With）のサブメニューから「OpenFocusで深度合成（OpenFocusBridge）」を選びます。
3. Capture Oneの書き出し設定（既定は16bit TIFF・100%）で書き出され、OpenFocusBridgeの画面が開きます。
4. 設定を選んで［OpenFocusで合成］を押します。

| 項目 | 内容 |
|---|---|
| 方式 | OpenFocus A / B（深度マップ）/ C（ピラミッド）。OpenFocusの `-m` |
| 位置合わせ | なし / ECC（既定）/ ホモグラフィ / ECC＋ホモグラフィ / OpenFocus。OpenFocusの `-a` |
| 保存形式 | TIFF / PNG / JPEG。Capture OneはBMP・WebPを取り込めないため、選択肢にありません（ファイル名に .bmp・.webp を入力しても合成できません） |
| 保存先 | フォルダーはCapture Oneが指定した場所（元の画像のフォルダー）。ファイル名は変えられます（欄をクリックすると全体が選ばれ、そのまま入力すると置き換わります）。拡張子を省くと保存形式の拡張子を付けます |
| 終了時に中間ファイルを削除 | ON：合成結果だけをCapture Oneに取り込みます。OFF：Capture Oneが書き出した中間ファイル（TIFF）も取り込みます |

- 合成が終わると画面が閉じ、合成結果がCapture Oneに取り込まれます。［キャンセル］で閉じると何も取り込みません。
- 方式などの選択、画面の位置・大きさ、一覧の列幅は次回に引き継ぎます。

### OpenFocusの場所

OpenFocusが既定の場所にないときは、画面が開いたときに案内が出ます。OpenFocusをインストールした場所の `OpenFocus.exe` を選んでください。インストールしていない場合は、先にOpenFocusをインストールしてください。後から［設定］→［OpenFocusの場所］でも変えられます。

### 言語

［設定］→［言語 / Language］で日本語と英語を切り替えられます。最初はWindowsの表示言語に合わせます（日本語以外は英語）。Capture Oneのメニューの項目名は、Capture Oneを再起動すると切り替わります。

## 更新

古い版を削除せずに、新しい `.coplugin` を導入と同じ手順（［環境設定］→［プラグイン］→［＋］）で選びます。上書きの確認が出たら上書きしてください。設定は引き継がれます。

## 削除（アンインストール）

Capture Oneの［編集］→［環境設定］→［プラグイン］で「OpenFocusBridge」を選び、［−］を押して削除します。アンインストール用のプログラムやスクリプトはありません。

［−］で削除しても、OpenFocusBridgeの設定などのデータは残ります。**プラグインのデータも含めて消す場合は**、Capture Oneを終了してから、PowerShellで次を実行してください（スタートメニューで「PowerShell」と入力して起動し、貼り付けてEnter）。

```powershell
Remove-Item -LiteralPath "$env:LOCALAPPDATA\OpenFocusBridge", "$env:TEMP\OpenFocusBridge", "$env:LOCALAPPDATA\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log", "$env:LOCALAPPDATA\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge-Previous.log" -Recurse -Force -ErrorAction SilentlyContinue
```

消えるもの：

| 場所 | 中身 |
|---|---|
| `%LOCALAPPDATA%\OpenFocusBridge\` | 設定（`settings.json`：方式などの選択、OpenFocusの場所、言語、画面の位置・列幅） |
| `%TEMP%\OpenFocusBridge\` | Capture Oneとの受け渡し用の一時ファイル（通常は残りませんが、異常終了などで残ることがあります。残ったものは30日たつと、次に合成の画面を開いたときに自動で消えます） |
| `%LOCALAPPDATA%\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log`（と `…-Previous.log`） | プラグインのログ（Capture Oneが書きます。10MBを超えると `…-Previous.log` に切り替わるので、際限なく大きくはなりません） |

合成結果や、Capture Oneに取り込んだ画像は消えません。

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
| 更新がうまくいかない | 古い版を［−］で削除し、Capture Oneを再起動してから、新しい `.coplugin` を入れてください |

- プラグインのログ：`%LOCALAPPDATA%\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log`
- 合成中、書き出された画像と同じフォルダー（Capture Oneの一時フォルダー）に隠しフォルダー `.OpenFocusBridge-…` を作業用に作り、終わると消します（中身は画像へのハードリンクで、画像そのものは消えません）。

## ソースコードとビルド

- `OpenFocusBridge`：合成の画面（WPF / .NET 10）。ロジックは `OpenFocusBridge.Core`、検証は `OpenFocusBridge.Checks`（`dotnet run --project OpenFocusBridge.Checks -c Release`）。
- `OpenFocusBridgePlugin`：Capture Oneのプラグイン（.NET Framework 4.7.2 / x64）。ビルドにはCapture Oneに同梱の `PhaseOne.Plugin.dll` が必要です（既定は `C:\Program Files\Capture One\Capture One\PluginHost\PhaseOne.Plugin.dll`。MSBuildプロパティ `PhaseOnePluginDll` で変えられます）。このDLLはリポジトリにも配布物にも含みません。
- `dotnet build OpenFocusBridge.sln -c Release` のあと、`pwsh -File scripts\Build-Coplugin.ps1` で `bin\Package-<版>\` に `.coplugin` とSHA256を作ります。
- 仕様と経緯は [設計.md](設計.md)、変更履歴は [HISTORY.md](HISTORY.md)（どちらも日本語のみ）。

## ライセンス

[MIT License](LICENSE)（Copyright (c) 2026 af）。ソースコード、文書、アイコン、配布物のすべてが対象です。ライセンスの条文は英語の原文（LICENSE）が正です。

- Capture One、OpenFocus、.NETはこのプラグインに含まれていません。それぞれの利用条件に従ってください。
- Capture One、OpenFocus、.NET、Windowsは、それぞれの権利者の商標または登録商標です。このプラグインは非公式のもので、これらの権利者とは関係ありません。
