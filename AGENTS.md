# OpenFocusBridge 作業規約

- 採用した共通規約：W:/dev/00.規約・運用資料 の CHANGELOG.md `2026-12-07 AF-TimelapseMaker 1.0.1 公開` 時点。以後の共通規約の改訂は、ユーザーの指示がない限り本プロジェクトへ反映しない。
- 優先順位：ユーザーの明示指示 > 本規約 > 共通規約。
- 運用・メンテナンス中に見つかった問題で規約を追加する場合は、まず本規約に記録して本プロジェクトにのみ適用する。共通規約とするかはユーザーが都度決定する。
- 仕様の正は [設計.md](設計.md)。仕様を変えるときは設計書を先に更新する。

## プロジェクト固有の決定事項

未定の項目は「未定」と書き、決定時に更新する。

| 項目 | 内容 |
|---|---|
| 対象プラットフォーム | Windows |
| 製品プロジェクト | `OpenFocusBridge/OpenFocusBridge.csproj`（.NET 10 / WPF、EXE名 `OpenFocusBridge.exe`）。ロジックは `OpenFocusBridge.Core`、検証は `OpenFocusBridge.Checks`（コンソール）。Capture Oneプラグインは `OpenFocusBridgePlugin/OpenFocusBridgePlugin.csproj`（.NET Framework 4.7.2 / x64 のDLL。Capture One同梱の `PhaseOne.Plugin.dll` を参照し、同梱しない） |
| バージョン設定元 | `VERSION.txt`（3桁） |
| Windowsリリース出力 | `bin/Release-<Version>/`（ブリッジ一式）と `bin/Release-<Version>/CaptureOnePlugin/`（プラグイン）。配置先と同じ構成 |
| 検証方法 | `dotnet run --project OpenFocusBridge.Checks -c Release`（UIを使わない検証）。画面での確認は設計書 §6。Capture One上での確認はユーザーが `C:\usr\OpenFocusBridge` の配置で行う |
| 公開先 | ソースコードと配布物をGitHubで公開する前提（push・公開はユーザーの指示があるときのみ）。配布物は `.coplugin`（設計.md §7）。`scripts/Build-Coplugin.ps1` で `bin/Package-<Version>/` に作り、公開の準備で `Distribution/` へ `.coplugin`・`.sha256` を置いて `Distribution/README.md`・`README.ja.md` を更新する |
| 配置先 | `C:\usr\OpenFocusBridge\`（下記「配置とCapture Oneへの登録」）。ユーザーデータは `%LOCALAPPDATA%\OpenFocusBridge\` にあり、配置先には置かない |
| Capture Oneへの登録 | 開発中は、プラグインを `%LOCALAPPDATA%\CaptureOne\Plugins\<id>`（1.5.0から `naoki927higuchi.openfocusbridge`、1.4.0までは `local.openfocusbridge`）から `C:\usr\OpenFocusBridge\CaptureOnePlugin` へのジャンクションで登録（2026-12-14 ユーザー指示。配布の検討後も継続と決定）。「プログラムから開く」への登録は行わない（プラグイン経由にしたため） |
| 利用者が別途用意するランタイム・外部ツール | .NET 10 Desktop Runtime（x64）、OpenFocus デスクトップ版（既定の場所 `C:\Program Files\OpenFocus\OpenFocus.exe`。アプリの［設定］で変更可） |
| 製品ライセンス | MIT（`LICENSE`、Copyright (c) 2026 af）。ソースコード・文書・アイコン・配布物のすべて。共通規約の既定（CC BY 4.0・ブランド素材の除外）は採らない（2026-12-15 ユーザー決定。設計.md §7「公開の方針」） |
| 第三者ライセンス表記 | 不要（NuGetパッケージ・第三者ライブラリの同梱なし。`PhaseOne.Plugin.dll` は参照のみで同梱しない）。READMEに商標と非公式である旨を書く |
| 文書の言語 | 日本語と英語。正本は日本語、英語は公式の翻訳（`README.ja.md` が正本、`README.md` が翻訳。`Distribution/` も同じ）。`LICENSE` は英語の原文が正 |

## 構成管理

- バージョンはSemantic Versioningの `メジャー.マイナー.パッチ`。最初のビルド成果物は `1.0.0`。上位の番号を増やすときは下位を0に戻す。
- メジャー更新は互換性を破棄する変更で、ユーザーの指示または定義された明確な設計変更に基づく場合のみ行う。マイナー更新（互換性を保つ機能追加）・パッチ更新（不具合修正・軽微なリファクタリング・調整）は開発者の判断で行う。
- ソリューションルートの `HISTORY.md` に各バージョンの日時と変更概要を記録する。バージョンをインクリメントしてHISTORY.mdを更新するタイミングで、バージョン更新用のGitコミットを作成する。
- 成果物・バージョン設定元・HISTORY.mdの版数を一致させる。規約・配布手順だけの変更で既存バイナリの版数を変更しない。

## Git・GitHub

- ローカルGit管理はソリューション単位で行う。初回コミット前に.gitignoreを整備し、秘密情報・実環境の接続設定・ビルド出力・開発用ZIPを追加しない。
- 作業開始時に `git status` を確認し、未コミット変更を勝手に破棄しない。既存履歴を書き換えず、新しいコミットを追加する。
- まとまった変更と必要な検証の完了時に、個別の指示を待たずにローカルコミットを作成する。
- GitHubリポジトリ作成・リモート設定・push・Public化はユーザーの指示がある場合のみ、指示の範囲で行う。ローカルコミットを自動pushの指示として扱わない。

## Windows

- 開発用ZIPは作成しない。Releaseは上表のバージョン別出力先へEXEと必要なDLL・データを直接出力し、その場所のEXEを起動・検証する。完了報告の起動リンクもそのEXEを指す。
- 異なるバージョンの出力を混在させず、旧バージョンの出力を上書きしない。出力と中間生成物はGit管理対象外。
- MSIXやコンテキストメニュー登録など、インストールが必要な検証は別途行う。
- 公開準備の時点でだけ、検証済みReleaseから配布ZIPを作成・検証し、ZIP・SHA256・版数と変更概要を `Distribution/` に置いてGit管理する。`Distribution/README.md` の最新版案内を同じコミットで更新する。
- 配布ZIPは1ファイル100MB未満とする。ランタイムや外部ツールは同梱せず、上表の必要物・入手先・導入方法を `Distribution/README.md` と同梱READMEに記載する。100MB未満にできない場合はユーザーに相談する。
- 公開済みZIPを同じ版数で上書きしない。旧ZIPを削除しない。公開準備・コミット・pushは分けて実行する。
- 第三者ライセンス表記は実際に同梱するコンポーネントに限る。

### 配置とCapture Oneへの登録（2026-12-14 ユーザー指示。本プロジェクト固有）

- 以前の固定の出力先 `bin/Release/`（ビルドのたびに複製）は取りやめた。代わりに、ポータブルアプリのフォルダー `C:\usr\OpenFocusBridge\` にブリッジとプラグインを置き、そこをCapture Oneに登録する。ユーザーの動作確認はこの配置で行う。完了報告の起動先もここを指す。
- 構成：`C:\usr\OpenFocusBridge\OpenFocusBridge.exe`（ブリッジ一式）、`C:\usr\OpenFocusBridge\CaptureOnePlugin\`（`OpenFocusBridgePlugin.dll`・`manifest.xml`）。プラグインは一つ上のフォルダーのブリッジEXEを起動する。
- 配置は `scripts/Deploy-Usr.ps1` で行う。検証済みの `bin/Release-<Version>/` からpdbを除いて写し、全ファイルのSHA256を照合する。古い配置はごみ箱へ移す。プラグインのジャンクションも作り直す。新しい版を検証したら、この手順で配置する（共通規約の「正式配置は指示があるときのみ」に対する、本プロジェクトだけの例外）。
- Capture Oneは自分のプラグインフォルダー（`%LOCALAPPDATA%\CaptureOne\Plugins\`）しか見ないため、ジャンクションで `C:\usr` を参照させる。ジャンクション名はmanifest.xmlのidと同じにする（`Deploy-Usr.ps1` の `$pluginId`）。配布用の `.coplugin` をCapture Oneに入れて試すときは、同じidのジャンクションを先に外す（`-Unregister`）。登録を外すときは `Deploy-Usr.ps1 -Unregister`（ジャンクションだけを消し、配置は残す）。
- プラグインDLLは、Capture Oneのプラグインホストが `Assembly.LoadFrom` で読み込むため、Capture Oneの起動中は使用中で上書きできない。プラグインを更新するときはCapture Oneを終了する（スクリプトは起動中なら止まる）。ブリッジEXEは別プロセスで、開いているあいだだけ使用中になる。ブリッジだけの更新は、Capture Oneの起動中でも `Deploy-Usr.ps1 -BridgeOnly` でできる。
- `bin/Release-<Version>/` は版数別に残し、上書きしない。
