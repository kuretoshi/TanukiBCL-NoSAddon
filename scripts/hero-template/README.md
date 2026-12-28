# 作画テンプレートの再生成

絵を描く方は [制作手順](../../docs/design/hero-costume-template/README.md) を参照してください。以下は標準衣装やツールを更新する方向けです。

Node.js と Chrome を使います。リポジトリ内の `addon/MoreCosmic`、`docs/artwork/hero-parts.json`、`scripts/hero_part_art.py` を参照します。ゲームの起動は不要です。

1. このディレクトリで `npm ci --ignore-scripts` を実行します。
2. 既存の Playwright を Node.js が解決できるようにします。共有環境では `NODE_PATH` に共有の `node_modules` を指定できます。手元にない場合は `npm install --no-save --ignore-scripts playwright` で追加できます。Chrome の代わりに Edge を使う場合は環境変数 `HERO_BROWSER` を `msedge` にします。
3. `npm run build` で [配布用ZIP](../../docs/design/hero-costume-template/TanukiBCL-HeroCostume-Template.zip) と単体確認用の `dist/HeroCostumeStudio.html` を生成します。ZIPの原稿はブラウザ側と共通の関数を使います。
4. `npm test` でZIPの収録内容、PSDのレイヤーとガイド、両役職の全動作、PSD・PNGの読み込み、素材ZIPへの書き出し、狭い画面での表示を検証します。

`index.html` はビルド前の雛形です。配布用HTMLにはライブラリ、ライセンスと標準見本を埋め込むため、受け取る側でのインストールや通信はありません。コマ構成が変わった場合は `build.cjs` の検査、`app.js` の再生・ガイド、`test.cjs` と制作手順を一緒に見直してください。
