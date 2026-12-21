# モディファイア個別アイコン（未公開）

小さな名前表示でも区別できる白黒の透過PNGを6種類作成。既存のフルカラーHUDイラストは維持し、役職アイコンと名前・リザルトのモディファイア表示に使う。

| モディファイア | 図柄 | 素材 |
| --- | --- | --- |
| ビビリ | 汗をかいた怖がりクルー | [Bibiri.png](../addon/Resources/ModifierIcons/Bibiri.png) |
| おしゃべり | 2つの吹き出し | [Talkative.png](../addon/Resources/ModifierIcons/Talkative.png) |
| リミットスピーチ | マイクとストップウォッチ | [LimitSpeech.png](../addon/Resources/ModifierIcons/LimitSpeech.png) |
| NGワード | 禁止線入りの吹き出し | [NGWord.png](../addon/Resources/ModifierIcons/NGWord.png) |
| ダイイングボイスメッセージ | マイクを持つ幽霊 | [DyingVoiceMessage.png](../addon/Resources/ModifierIcons/DyingVoiceMessage.png) |
| ビットキャラクター | 角張ったピクセルクルー | [BitCharacter.png](../addon/Resources/ModifierIcons/BitCharacter.png) |

ビビリ・おしゃべり・リミットスピーチは従来の短縮文字をNoS標準の小型スプライトタグに変更。NGワードは終了時のワード表示とアイコンを併記する。ビットキャラクターは進行段階の文字を残す。ダイイングボイスは従来どおり全情報を見られる視点とリザルトに限定し、本人へ隠す割り当てをアイコンから漏らさない。

生成手段は組み込み`image_gen`。各素材を個別に生成し、ビビリの余白だけ同ツールで修正。背景のアルファを保持して保存した。[使用したプロンプト一式](design/modifier-icons-2026-12-21.json)を記録している。

素材の目視・透過確認、NoSスクリプトのコンパイルを実施。NoSの実際のフォントアトラス・縮小表示と複数プレイヤーでの見え方は未検証。

検証：全130スクリプトがWindows・Android向けにコンパイル成功（Windowsのエラー0・警告0）。PNG6点の透過チャンネル・見える範囲の余白・サイズ・SHA-256を確認し、[素材記録](design/modifier-icons-assets-2026-12-21.json)に保存した。画像編集・生成は組み込みimage_genのみを使用した。
