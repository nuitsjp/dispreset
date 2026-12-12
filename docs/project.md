# DisPreset のプロジェクト定義

## 1. 目的と範囲

複数のディスプレイを使う人が、Windows で調整した作業環境を用途別に記憶し、必要なときに再現できるようにする。新しい配置の作成やディスプレイ設定の個別編集は Windows で行う。

## 2. 制約・品質要求・受け入れ条件

対応環境と利用者向けの制限は [README](../README.md#動作環境と制限) を参照する。ディスプレイと設定の操作はローカルユーザーの権限で行う。Windows が構成を受理できない場合は、保存済みの内容を変えずに理由を知らせる。画面の切り替え中は、ウィンドウとタスクトレイの両方で重複操作を受け付けない。

<a id="usecases"></a>
## 3. ユースケース一覧

| ユースケース | 主アクター | 目的 | 実現パターン |
| --- | --- | --- | --- |
| [構成の保存](usecases/構成の保存/README.md) | 利用者 | 既存の表示設定を再利用できるようにする | [UCP-1](design/UCP-1.md) |
| [構成の切り替え](usecases/構成の切り替え/README.md) | 利用者 | 登録した表示設定を再現する | [UCP-1](design/UCP-1.md) |
| [常駐の設定](usecases/常駐の設定/README.md) | 利用者 | サインイン時から切り替え操作を使えるようにする | [UCP-1](design/UCP-1.md) |
| [アプリの更新](usecases/アプリの更新/README.md) | 利用者 | 新版の通知を受け、同意したときに更新する | [UCP-2](design/UCP-2.md) |

<a id="design"></a>
## 4. 確認した事実

Windows 11 向けの以下の仕様を 2026-12-12 に確認した。

- [QueryDisplayConfig](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-querydisplayconfig) はアクティブ経路と全経路を区別し、仮想モードと仮想リフレッシュレートを扱う。
- [DISPLAYCONFIG_SOURCE_DEVICE_NAME](https://learn.microsoft.com/windows/win32/api/wingdi/ns-wingdi-displayconfig_source_device_name) は表示元の GDI デバイス名を返す。物理ディスプレイごとの「識別」番号との一致は保証されていない。
- [SetDisplayConfig](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setdisplayconfig) は指定した経路の事前検証、適用、OS への保存を指定できる。
- [DISPLAYCONFIG_SOURCE_MODE](https://learn.microsoft.com/windows/win32/api/wingdi/ns-wingdi-displayconfig_source_mode) はメイン画面の原点と、表示領域を隙間や重なりなく配置する条件を定めている。
- [モニターのデバイスインターフェイス](https://learn.microsoft.com/windows-hardware/drivers/install/guid-devinterface-monitor) を指定して [着脱通知を登録](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerdevicenotificationw) する。
- [RegisterHotKey](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey) の戻り値で登録可否を判断し、長押しの繰り返しを抑止する。
- [Run キー](https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys) でユーザー単位のサインイン時起動を設定する。
- [GitHub の最新リリース API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) と [配布ファイル取得 API](https://docs.github.com/en/rest/releases/assets#get-a-release-asset) から、版とファイルの識別子、サイズ、ダイジェスト、本体を取得する。
- [Windows SDK のデバイス情報種別](https://learn.microsoft.com/windows/win32/api/wingdi/ne-wingdi-displayconfig_device_info_type) は HDR と広色域の変更要求を区別する。
- 拡大率は [非公開の要求と相対値の実装例](https://github.com/lihas/windows-DPI-scaling-sample/blob/master/DPIHelper/DpiHelper.h) と [Windows の倍率モード](https://learn.microsoft.com/windows-hardware/manufacture/desktop/dpi-related-apis-and-registry-settings) を参照する。公開仕様による動作保証はない。

<a id="commands"></a>
## 5. 実行・切り替え・検証手順

[開発環境](../README.md#開発環境) を用意する。リポジトリ直下で `pwsh -File scripts/verify.ps1` を実行し、文書、書式、Release ビルド、部品テストと画面テストの終了コードがすべて 0 となることを確認する。`-Package` を指定すると検証後に `release/DisPreset-win-x64.zip` を作る。

画面テストには、物理ディスプレイのあるローカルデスクトップが必要。画面が表示され、実機の読み取りと事前検証が行われる。設定の変更要求はテストプロセス内だけに記録し、Windows に書き込まない。本番アプリにテストモードはない。

CI では `-NoPhysicalDisplays` で実機読み取りの3件を除く。接続変更、更新、自動起動、ショートカットの画面テストはテスト用の表示構成で実行する。ショートカットは空いている2つの数字を一時登録し、テストのウィンドウにだけ通知を送る。インストーラーを作るときは `-Package` の後に `pwsh -File scripts/installer.ps1 -Version <版>` を実行する。リリース時は `app/DisPreset.csproj` の Version を3要素の数字で指定し、一致する `vX.Y.Z` タグをプッシュする。[リリースと更新](design/UCP-2.md) に従い、CI が検証と公開を行う。

実際の変更は、利用者が画面を一時的に変更できる環境で [使い方](../README.md#使い方) に沿い、異なる構成を二つ保存して往復し、Windows の設定と配置図を照合する。メイン画面や中間の画面を外したときは、残った画面の配置と適用台数を確認し、再接続後に同じプリセットで元の配置に戻ることを確認する。タスクトレイからも確認操作なしで確定することを確認する。DPI と HDR は対応するディスプレイで異なる値の再現と復元を確認する。
