# 崩壊市街・第零区

タヌキ丼 β48（Build 87）には第零区 0.3.2 が含まれます。Windows 版 NoS v3.8.10.1 のヒーローモードで遊べます。参加者全員で同じ版を使ってください。Android 端末での第零区のプレイには対応していません。

## 遊び方

1. 手動更新の場合は NoS を終了し、`Addons` にあるタヌキ丼を配布版の `TanukiBCL-NoSAddon.zip` に差し替えます。ZIP は解凍しません。
2. ホストがヒーローモードに切り替え、ロビーの「編集」→「ゲーム設定」で赤白の電波塔を選びます。「WARD ZERO」のバナーが目印です。
3. 再戦時はマップを選び直してください。別のゲームモードに切り替えると通常マップに戻ります。

市街地には10の区域と9台のタスク端末があります。病院は赤、電波塔は黄、地下鉄口は青緑、変電所はオレンジです。街区の内側の歩道は背景で、通れる道はミニマップ上の薄い青の部分です。電波塔は局舎の屋上にあり、塔の背後を通るとプレイヤーの一部が隠れます。北側の通りは東西に通り抜けられます。

## 旧テスト版からの移行

通常のタヌキ丼から更新する場合は、この作業は不要です。旧テスト版で以下を個別に導入した場合に限り、ゲームを終了し、導入したファイルをゲーム外に退避してください。

- `BepInEx/plugins/AUMapRuntime.dll`
- `BepInEx/plugins/ZeroWard.Compat.dll`
- `BepInEx/AUMaps/ZeroWard.zip`
- `BepInEx/config/dolly.aumapruntime.cfg`

外付けの AUMapRuntime や ZeroWard.Compat が読み込まれていると、二重登録を防ぐため同梱版の第零区は起動しません。ほかのカスタムマップが外付け版を必要とする場合は、別の NoS 環境でお試しください。

## 開発者向け

配布用の [ライブラリ](../../../addon/Libraries/TanukiBCL.ZeroWard.dll) は、[AUMapSystem 65a98ad](https://github.com/Dolly1016/AUMapSystem/tree/65a98ad1d1fc3c088879d21571965a49e76fbb06) のランタイムの一部と、このフォルダーのコードを含みます。[MIT ライセンス](../../../addon/Licenses/AUMapSystem.txt) を同梱しています。通常のアドオンのパッケージ作成にはライブラリの再ビルドは不要です。

ライブラリを再ビルドする場合は、初期化済みの NoS のフォルダーを環境変数 `AUMAP_GAME_DIR` に、上記リビジョンのソースのルートを `AUMAP_SOURCE` に設定します。次の例では、リポジトリ直下から PowerShell 7 で同梱版の地図と選択画面の画像を取り出し、地図を検証してからビルドします。既存の制作素材がある場合は取り出しを省いてください。

```powershell
$ErrorActionPreference = 'Stop'
$project = 'maps/ZeroWard/compat'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path 'addon/Libraries/TanukiBCL.ZeroWard.dll').Path))
foreach ($name in 'ZeroWard.zip','Icon.png','Banner.png','Name.png') {
    $folder = if ($name -eq 'ZeroWard.zip') { 'dist' } else { "$project/Art" }
    $dir = New-Item -ItemType Directory -Path $folder -Force
    $inputStream = $assembly.GetManifestResourceStream("Ward.$name")
    try {
        $outputStream = [IO.File]::Open((Join-Path $dir.FullName $name), 'CreateNew')
        try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
    } finally { $inputStream.Dispose() }
}
py -3.12 tests/zero_ward.py dist/ZeroWard.zip
if ($LASTEXITCODE) { throw 'Map test failed.' }
dotnet build "$project/TanukiBCL.ZeroWard.csproj" -c Release "-p:RuntimeRoot=$env:AUMAP_SOURCE"
if ($LASTEXITCODE) { throw 'Build failed.' }
```

出力は `maps/ZeroWard/compat/bin/Release/net6.0/TanukiBCL.ZeroWard.dll` です。マップを更新したら、検証したライブラリを `addon/Libraries/` に反映してから `./scripts/package.ps1` を実行します。
