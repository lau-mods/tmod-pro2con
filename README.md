# test — Terraria Mod

Terraria 1.4.4.9 / tModLoader 2026.09 系向けの C# Mod 開発プロジェクト。

## 開発環境

- .NET SDK 8.0 Arm64 (C# 12、Apple Silicon ネイティブ)
- Steam 版 tModLoader
- Visual Studio Code + C# / C# Dev Kit
- 親ディレクトリの `tModLoader.targets` から Steam 版の DLL とビルド設定を参照する。

## ビルド

VS Code でこのフォルダを開き、**Cmd + Shift + B** で Mod をビルドする。
タスクの「Mod: Compile only」は C# のコンパイルのみ実行する。

ターミナルから実行する場合:

```sh
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet build --disable-build-servers -p:UseSharedCompilation=false
```

コンパイルのみ:

```sh
dotnet build -p:BuildMod=false --disable-build-servers -p:UseSharedCompilation=false
```

Mod ファイルは `../../Mods/test.tmod` に生成される。
ゲーム内の Mod 管理画面で test を有効化し、Mod をリロードする。
ゲーム内の「Mod ソース」からもビルドできる。

## ファイル構成

- `test.cs`: Mod のエントリーポイント
- `test.csproj`: C# プロジェクトと tModLoader 参照
- `build.txt`: Mod 名・作者・バージョン
- `Localization/`: 翻訳テキスト
- `Properties/launchSettings.json`: tModLoader の起動プロファイル
- `.vscode/`: エディター拡張機能とビルドタスク
- `global.json`: .NET 8 SDK の選択設定

新しいアイテムや NPC などは必要に応じて `Content/` などに追加する。

## VS Code の SDK 検出

Apple Silicon 版 SDK は `~/.dotnet` にあり、ログインシェルの PATH に設定済み。
VS Code を完全に終了して再起動すると、新しい PATH が反映される。
`dotnet --info` の Architecture が arm64 であることを確認する。
