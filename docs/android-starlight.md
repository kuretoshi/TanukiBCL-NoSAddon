# Android版Starlightへの対応

調査・修正日: 2026-12-09。Android実機での起動・プレイは未検証です。β26 / Build 65は、公開済みβ25 / Build 64へ今回のAndroid修正だけを移植し、ソナーマン・音声認証タスク・ビットキャラクター等を保持した版です。

配布物: `TanukiBCL-NoSAddon.zip`。初期調査時の98ソースに対し、β26では最新版の122ソースを対象に再検証しています。リリースのSHA-256一覧と検証記録も添付します。ゲームへの自動導入は行っていません。

β26のZIPは12,284,932 bytes・248エントリーです。SHA-256は `a9233e199d533393a225969609dffcab55565f52bd67e02e41026f38f7f912b0`。全エントリーを配布ソースと照合済みです。[リリースノート](releases/2026-12-09-beta26.md)・[検証記録](releases/2026-12-09-beta26.json)を参照してください。

## 根本原因と切り分け

提供ログはAndroid ARM64、BepInEx 6.0.0-starlight.642、.NET 10.0.13-dev、NebulaAndroid 3.8.2-3です。アドオンの通信型を解決できず、CS1069・CS0103と派生エラーによりスクリプト全体が破棄されています。

Nebulaの `AddonScriptManagerLoader.SetUp()` は `AppDomain.CurrentDomain.GetAssemblies()` によって、その時点でロード済みのアセンブリだけを参照一覧に保存します。Androidコンパイラはその一覧を `MetadataReference.CreateFromFile()` に渡します。DLLがランタイムに存在しても、スナップショットに含まれなければスクリプトはその型を参照できません。

Starlight 2.3.2（Build 2320、2026-12-05公開）の公式APKをメモリー上で開き、`assets/dotnet.zip` に次のDLLが含まれることを確認しました。APKやランタイム一式は作業フォルダーに保存していません。

| DLL | 展開時サイズ |
| --- | ---: |
| System.Net.Sockets.dll | 692,224 bytes |
| System.Net.Security.dll | 680,448 bytes |
| System.Net.NameResolution.dll | 100,352 bytes |

APKには `lib/arm64-v8a/libSystem.Security.Cryptography.Native.Android.so` もあります。したがって確認した配布物では「DLLが配布されていない」ことが原因ではなく、コンパイラへの参照登録漏れと判断できます。ただし、提供ログを出した端末そのもののファイル一覧や参照スナップショットは取得できていません。

ローカルの.NET 10.0.11の実装DLLを使い、上記3 DLLだけを参照一覧から除くと、未修正ソースおよび最小再現コードで同じCS1069・CS0103が再現しました。`Version=10.0.0.0` は型転送先のアセンブリ識別情報です。これだけでDLLのバージョン不整合とは判定できません。

また、Nebulaは `Libraries/` を展開・ロードしますが、Android側の `Compiler.Compile()` にその `loadedLibs` を追加していません。PC側の `--reference` と挙動が異なります。今回の問題はDLLの同梱だけでは解決しません。

調査した一次資料:

- [Nebulaのアドオン参照収集・読み込み](https://github.com/Dolly1016/Nebula-Public/blob/master/NebulaPluginNova/Scripts/CSScript.cs)
- [検証に使ったAndroidコンパイラのソース](https://github.com/Dolly1016/Nebula-Public/blob/04de842decefef7d701a38bbc2c968b15ff4a1c6/NebulaAndroid/CSScriptAndroid/Compiler.cs)
- [Starlight 2.3.2の公式配布](https://github.com/All-Of-Us-Mods/starlight-releases/releases/tag/2320)

## 修正内容

同一のアドオンZIPをWindowsとAndroidで使用します。Nebula Androidが定義する `ANDROID` シンボルでコンパイル経路を選びます。型解決に失敗してから実行時のOS判定を行う方式にはしていません。

| ファイル | 変更と理由 |
| --- | --- |
| `addon/Scripts/AndroidNetwork.cs` | Android専用の薄い通信互換層。実行中のランタイムから、バージョンを固定せず `Assembly.Load(AssemblyName)` で必要な型を解決し、公開APIを呼び出す。TCP・UDP・DNSとTLSサーバー認証を維持する。 |
| `addon/Scripts/VoicePlatform.cs` | AndroidはAndroid／Web版ベタクルを使用するため、PC連携を不要とする方針を一か所で定義する。 |
| `addon/Scripts/AddonLinkServer.cs` | AndroidではTCP型を互換層へ切り替える。フレーム処理の引数は既存APIと共通の `Stream` にする。 |
| `addon/Scripts/DirectVoiceServer.cs` | AndroidのTCP・DNS・TLS呼び出しを互換層へ切り替える。TLS・認証・フレーム・トークン・時限チケットのプロトコルを保持する。リスナー生成失敗時にも証明書を解放する。 |
| `addon/Scripts/DirectVoiceEndpoint.cs` | AndroidのDNSを互換層へ切り替える。AndroidではTLS等の失敗理由を既存のステータス表示へ反映する。 |
| `addon/Scripts/VoiceBridge.cs` | AndroidはPC向けUDP自動検出や `voice-role.json` の作成を行わない。ホストRPC・直接入力の受信を残す。Androidの役職起動を、PC用ソケットや共有フォルダーの存在から切り離す。 |
| `addon/Scripts/AddonLinkRuntime.cs` | AndroidではPCベタクル向けTCP待受とディスクリプター公開を開始しない。 |
| `addon/Scripts/HeroSpeechHost.cs` | AndroidではPC側音声認識向けのUDP・ファイル公開を開始しない。既存の役職処理、受信RPCや統合入力ハンドラーは残す。 |
| `addon/Scripts/HostVoiceRelay.cs` | AndroidではPC向けUDPポーリングを登録しない。ホストからの音量RPCの受信登録は維持する。 |
| `addon/Scripts/LobbyVoiceStatus.cs` | AndroidではPC版ベタクルの未接続・バージョン警告を登録しない。通信互換層のエラーはNebulaの `TanukiNetwork` ログへ出す。 |
| `addon/Scripts/TanukiAddonDataBridge.cs` | API探索対象に `NebulaAndroid` を加える。Android版NebulaはAPIソースを本体アセンブリへ含める構成のため、PCのアセンブリ名だけで探索しない。APIが未提供の場合のフォールバックは維持する。 |
| `addon/Scripts/MicrophoneTest.cs`、日英の `MicrophoneTest.dat` | Androidの音声入力待ちをAndroid／Web版向けの案内にする。Windowsの案内は維持する。 |
| `tests/NetworkCompatibility/*` | NebulaのAndroidコンパイラを変更せずリンクし、参照不足の再現、全スクリプトのコンパイル、生成DLLの参照・役職定義を検証する。 |
| `tests/AndroidNetworkTests.cs.txt`、`tests/Program.cs`、`tests/GateTests.csproj` | PC検知不要の方針、ディスクリプターを作らないこと、ホスト音量受信、互換層の通信・例外・依存欠落時の分離を検証する。 |
| `tests/DirectVoiceTests.cs` | 信頼していない証明書を標準クライアントが拒否するテストを追加する。 |
| `tests/AddonLink/AddonLinkTests.csproj` | 既存のTCPプロトコルテストをAndroid互換層でも実行可能にする。 |
| `README.md`、本書 | AndroidでのPC検知不要の方針と、確認範囲・制限を記録する。 |

互換層は型を必要時にだけ解決します。必須DLLやネイティブAPIが利用できない場合は、対象名・ランタイム・元例外をログに残し、元例外を持つ `IOException` で該当エンドポイントの既存エラー処理に伝えます。通常の `SocketException`、キャンセル、TLS認証エラーは元の例外を維持します。他の役職の登録時に通信型のロードを強制しません。

DLLの追加配布、ランタイムの置換、独自のアセンブリ解決順の変更はありません。追加DLLのライセンスや別ランタイム版との競合も発生させません。TLSの証明書検証コールバック、暗号スイート、TLSバージョンの既定値は変更していません。ループバック制限や既存クライアントとのワイヤープロトコルも保持しています。

## Windowsへの影響とAndroidの制限

Windowsでは従来の.NET型・PC連携・ロビー警告を使います。Android互換層はWindowsのスクリプト出力に含まれません。

AndroidではPC版ベタクルの起動を要求しません。PC専用の検知・UDP/TCP連携待受・共有ファイル公開は意図的に停止します。音声の役職判定は、対応する入力経路からデータが届くことが必要です。Android／Web版を起動しただけで、他アプリ内の音量や音声をアドオンが取得できるようになる修正ではありません。

ホスト音量RPCの受信と、既存の直接WSSサーバー実装を残しています。ただし、現在の `DirectVoiceSettings` は元から設定UIが廃止された空クラスであり、この修正でUIを復活・新設してはいません。直接WSSの通信テスト合格を、Android上でユーザーが設定できることの確認と混同しないでください。

音声認識・録音再生・ボイスエフェクト等について、PCベタクルが処理していた機能をAndroid／Web版だけで利用するには、クライアント側に対応するデータ受け渡し機能が必要です。今回、その新規連携プロトコルやクライアント実装は追加していません。役職の定義やゲーム内処理は削除していませんが、Androidのみで音声関連の全機能が使えるとは未確認の段階です。

NGワードのファイル選択・保存ダイアログは既存のWindows専用実装です。Androidでは既存のOS判定で失敗を表示し、アドオン全体の読み込みには影響しません。NGワード配布やプレイヤー入力等のゲーム内処理は保持しています。

## ビルド・テスト

| 検証 | 結果 |
| --- | --- |
| `nos_check`、Windowsの206参照・全122ソース | 成功、エラー0・警告0 |
| `scripts/validate-nos.ps1` によるインストール済みNoSコンパイラ | 成功。未使用usingのHidden診断のみ |
| 公開Androidコンパイラ＋.NET 10.0.11のメタデータ、上記3 DLLの参照を除外 | 最小コードでCS1069・CS0103を再現後、修正済み全122ソースがエラー0で成功 |
| 同じ検証をゲーム内.NET 6のメタデータで実行 | 成功 |
| 生成されたAndroid用DLLのPEメタデータ | 3 DLLへの静的参照なし。SuperHero、EvilHero、NGWord、VoiceStone、CloneRole、ParrotTrainer、WallEar、BitCharacter、Sonarman、VoiceAuthenticationTaskの定義を確認 |
| Windowsの `GateTests` 全体 | 成功。UDP、TLS/WSS、ホスト入力、役職ロジック、会議・再接続・期限・リプレイ拒否等 |
| Android分岐の通信・PC検知不要テスト、Windows上の.NET 8.0.13／10.0.11 | 成功。UDPのref引数、TCPキャンセル、DNS、例外維持、依存欠落の分離、ホスト入力、直接WSS |
| AddonLinkの実TCPハンドシェイク・ACK・コマンド・フォールバック | Windows分岐／Android分岐とも成功 |
| AddonData、VoiceStone、NGWordSubmissionの既存テスト | 成功 |
| β25のSonarman、VoiceAuthentication、BitCharacterの既存テスト | 成功。周回・範囲・音、単語ファイル・出題・再開、段階表示・衣装・歩行・ジップライン等 |
| Android実機・Starlight上でのコンパイル／役職登録／プレイ | **未検証** |
| Windowsゲーム本体での今回修正後のプレイ | **未検証**。コンパイラ・通信・ロジックテストまで |

コンパイル再現テストは実機エミュレーターではありません。Nebulaのコンパイラソースを使い、ローカルWindows版のゲーム参照と.NETの実装メタデータで不足参照を再現しています。ログの実機.NET 10.0.13-devそのものを実行したものではありません。

再実行例（既存のNebulaソースとゲームフォルダーを指定）:

```powershell
# β26を作業しているリポジトリのルートで実行します。
dotnet run --project tests/NetworkCompatibility/NetworkCompatibilityTests.csproj -p:NebulaSourceRoot=D:/VSCode/Nebula-Public-Upstream -- addon 'C:\Program Files (x86)\Steam\steamapps\common\Among Us NoS' --net10
dotnet run --project tests/GateTests.csproj
dotnet run --project tests/GateTests.csproj -p:DefineConstants=ANDROID -- --android-network-test
dotnet exec --fx-version 10.0.11 tests/bin/Debug/net8.0/GateTests.dll --android-network-test
dotnet run --project tests/AddonLink/AddonLinkTests.csproj -p:DefineConstants=ANDROID
```

最新の検証には上記コミットの `Compiler.cs` を単一ファイルで取得し、`-p:NebulaSourceRoot=...` の代わりに `-p:AndroidCompilerSource=<ファイルの絶対パス>` を指定しました。元ファイルへの改変はありません。テスト用のパス・ログ実装だけをスタブにしています。`--net10` はインストール済みの最新.NET 10ランタイムをメタデータ参照に使用します。

## 実機で追加確認する項目

1. 旧版ZIPと重複させずに修正版を導入し、コンパイルキャッシュを再生成して、`Compile Finished` と役職一覧を確認する。端末の `LogOutput.log` と `NebulaLog.txt` を保存する。
2. AndroidのロビーでPC版ベタクルの起動・更新警告が出ず、PC用TCP/UDP待受やディスクリプターが作成されないことを確認する。
3. Windowsホストからの音量RPCがAndroid側に届き、マイクテスト・声量判定・切断期限・会議状態が正しく反映されることを確認する。
4. Android／Web版だけを使う構成では、実際に利用する音声・ゲーム情報・音声認識の受け渡し経路を確認する。全員AndroidでPCを使わない場合は、既存のホストPC処理に頼れない点を確認する。
5. 直接WSSを別の呼び出し元から利用する場合は、AndroidのTLSサーバー、秘密鍵・証明書生成、LAN名解決、証明書の安全な信頼設定、アプリのバックグラウンド制約を確認する。証明書検証を無効化して回避しない。
6. ビビリ・おしゃべり・ヒーロー・NGワード・追加役職を実際に割り当て、各入力経路に対応した音声機能と、Windowsとの混在ロビーを確認する。
