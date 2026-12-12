# UCP-1. 表示構成の操作

| 役割 | 責務 | 実装パス |
| --- | --- | --- |
| 操作画面 | 現在の構成と保存済み構成を区別し、配置と詳細を表示する | `app/View/MainWindow.xaml.cs`、`app/View/LayoutPreview.cs` |
| タスクトレイ | プリセット名の選択を操作画面と同じ処理に渡す | `app/View/TrayIcon.cs` |
| 保存処理 | 名前と構成の読み書き | `app/PresetStore.cs`、`app/DisplayLayout.cs` |
| 切り替え | 適用前の退避、確認、確定、復元 | `app/DisplaySwitch.cs`、`app/View/KeepDialog.xaml.cs` |
| Windows 連携 | 画面の取得、出力経路の照合と適用、拡大率・HDR 操作 | `app/Windows/WindowsDisplays.cs`、`app/Windows/DisplayConfig.cs`、`app/Windows/DisplayEffects.cs` |

```mermaid
sequenceDiagram
  actor User as 利用者
  participant View as 操作画面
  participant Switch as 切り替え
  participant OS as Windows 連携
  User->>View: プリセットを適用
  View->>Switch: 保存済み構成
  Switch->>OS: 接続中の出力と照合し事前検証
  Switch->>OS: 直前の構成を取得
  Switch->>OS: 一時適用
  Switch->>User: 維持の確認
  User->>Switch: 変更を維持
  Switch->>OS: 確定して保存
  Switch->>View: 結果を表示
```

保存時は画面に表示した古い情報を使わず、保存操作の時点で再取得する。保存先の更新は [データ設計](data.md) に従う。

適用時は保存したデバイスパスと出力経路に対応する現在のアダプターとターゲットを調べ、各モードの識別子を差し替える。事前検証に失敗したら停止する。適用後は配置・向き・解像度・周波数を読み直して照合し、取得済みの拡大率と HDR に差があれば変更して再検証する。確定処理が成功した時点で完了する。

失敗、取り消し、時間切れでは、一時適用で有効になった画面の拡大率と HDR を戻してから直前の構成を復元する。確定処理に進むまでは Windows の構成データベースを更新しない。復元にも失敗した場合は手動確認を促す。

本体は `App` で `WindowsDisplays` を渡す。画面テストでは `IDisplays` の書き込みを記録に置き換える。
