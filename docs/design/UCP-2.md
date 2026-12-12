# UCP-2. リリースと更新

## ビルドと配布

`app/DisPreset.csproj` の Version をアプリとインストーラーに使う。`.github/workflows/release.yml` は Windows 上で `scripts/verify.ps1` と `scripts/installer.ps1` を実行する。後者は SHA-256 を照合した Inno Setup コンパイラーを作業ディレクトリに展開し、ZIP 内の本体のバージョンを確認して `installer/DisPreset.iss` をコンパイルする。

`scripts/test-installer.ps1` は隔離された CI 環境でテスト用の旧版をインストールし、配布版への上書き、アプリの起動、アンインストールとデータ保持を確認する。バージョンと一致するタグに限り、検証済みのインストーラーを GitHub Releases に添付する。公開ジョブだけがリポジトリへの書き込み権限を持つ。

## 更新

- `app/View/MainWindow.Updates.cs` が起動時と6時間ごとに非同期で確認する。1回の起動中に通知した版をメモリに記録し、確認の重複と再通知を抑止する。最小化中やトレイ常駐中は `app/View/TrayIcon.cs` からも知らせる。
- `app/GitHubUpdates.cs` は利用者の GitHub CLI で `nuitsjp/dispreset` の最新リリースを取得する。アプリはアクセストークンを読み出さない。確認は20秒、ダウンロードは120秒で打ち切る。
- `app/ReleaseAsset.cs` で公開済み安定版のタグ、版の大小、インストーラーの名前、識別子、サイズ、SHA-256 を検証する。利用者の同意後に同じリポジトリのアセット ID から取得し、ファイルを照合してからセットアップを起動する。
- セットアップの起動後にアプリを終了する。インストーラーは旧プロセスの終了を待ち、ユーザー単位のインストール先を更新し、新版を起動する。プリセットと自動復元設定を置くディレクトリはインストール対象外とする。
