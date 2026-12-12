# アーキテクチャ

## 1. システムコンテキスト

```mermaid
flowchart LR
  user["利用者"] --> app["DisPreset"]
  app <--> os["Windows のディスプレイ構成"]
  app <--> file["ユーザー別プリセットファイル"]
  app --> gh["GitHub CLI"]
  gh --> releases["GitHub Releases"]
  app --> installer["ユーザー単位のインストーラー"]
```

## 2. コンテナ

単一の .NET Framework 4.8.1 x64 プロセスで、WPF ウィンドウと Windows Forms の通知アイコンを同じ UI スレッドで扱う。ユーザー入力は [シナリオ](project.md#usecases)、ファイルは [保存形式](design/data.md)、Windows との境界は [表示構成の操作](design/UCP-1.md) に従って検証する。現在の表示設定は Windows から取得する。

<a id="patterns"></a>
## 3. 実現パターン

[UCP-1. 表示構成の操作](design/UCP-1.md) を、構成の取得、プリセットの管理と適用に使用する。
[UCP-2. リリースと更新](design/UCP-2.md) を、配布版の作成、更新確認と利用者の同意後の更新に使用する。

## 4. 設計上の制約

アプリを同一セッションで多重起動させない。ディスプレイの出力先を名称で推測しない。表示経路と表示モードの配列は Windows が返す組み合わせを維持する。

`tests/unit` では xUnit でファイル入出力、経路の再解決、確定・失敗時の分岐を検証する。`tests/e2e` では専用の STA プロセスから実際の WPF コントロールを操作し、テストごとに一時保存先を分ける。外部境界と実行方法は [検証手順](project.md#commands) を参照する。
