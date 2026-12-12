# DisPreset

Windows 向けの WPF アプリです。現在はテンプレートのノート管理サンプルが起動します。

## 開発環境

Windows x64 に .NET Framework 4.8.1 ランタイムと mise を用意し、リポジトリのルートで実行します。ビルド用の参照アセンブリは NuGet から取得します。

```powershell
mise trust
mise run setup
mise run dev
```

`mise run dev` は開発用の SQLite データベース `dev-data/notes.db` を使います。データを保存せずに試す場合は `mise run dev:mock` で起動します。

Visual Studio では `DisPreset.slnx` を開き、`app/DisPreset.csproj` をスタートアッププロジェクトに指定します。

## 検証

`mise run verify` で文書、書式、XAML、ビルド、単体・統合・画面操作テストをまとめて確認できます。

[製品の仕様](docs/project.md) は `docs/` で管理します。[移植元の参照アプリ](reference/README.md) は `reference/` に保存しています。
