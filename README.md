# Field of Glory II: Medieval 日本語化パッチ（非公式）

Steam 版「Field of Glory II: Medieval」に日本語を追加する、非公式のファン翻訳パッチとパッチツールです。

- ボタン 1 つで日本語化し、同じボタンで**日本語化前の状態に完全に戻せます**。
- ゲーム本体（実行ファイル・スクリプト・データ）は一切改変しません。ゲームに「日本語」という言語を追加する方式です。
- 配布 Zip には実行に必要なものがすべて含まれています（.NET のインストールは不要）。

> 本ツールは有志による非公式のものです。Slitherine Ltd. / Byzantine Games とは一切関係がなく、両社に問い合わせないでください。

## 動作環境

- Windows 10 / 11（64 ビット）
- Steam 版 Field of Glory II: Medieval（動作確認: バージョン 1.05.21、Steam ビルド 23909423）

## 使い方

1. [Releases](https://github.com/utausnskareshi/fieldofgloryii-japanese-mod/releases) から `FoG2MedievalJP-v*.zip` をダウンロードし、任意のフォルダに展開します。
2. ゲームを終了した状態で `FoG2MedievalJP.exe` を実行します。
   - ゲームが見つからない場合は、その旨を表示して終了します。
3. **「日本語化する」**を押します。完了後にゲームを起動すると日本語で表示されます。
   - ゲームを一度も起動したことがない場合は、ゲーム起動後に画面左上の旗ボタンから「日本語」を選んでください。
4. 元に戻すときは、もう一度ツールを起動して**「元に戻す」**を押します。
   ゲームをアンインストールするときも、先に「元に戻す」を実行してください（追加したファイルは Steam が削除しないため、ゲームフォルダに残ることがあります）。

### ゲームのアップデート後

Steam のアップデートや「ゲームファイルの整合性を確認」で日本語化が外れたり、英語テキストが更新されたりした場合、ツールが自動で検出して**「再適用する」**ボタンを表示します。押すと最新のゲームに合わせて日本語化し直します。
新しいバージョンのツール（翻訳の追加・修正）を実行した場合も「再適用する」が表示され、押すと翻訳が更新されます。

## 翻訳の状況

| 対象 | 状況 |
|---|---|
| メニュー・戦闘画面・部隊情報・ツールチップ・操作ヘルプ・解説文（`Data\Text`） | 翻訳済み（5,016 / 5,016 文字列） |
| キャンペーン・シナリオの文章（`Campaigns`） | 翻訳済み（3,449 / 3,449 文字列） |
| マルチプレイ用シナリオ（`Multiplayer`） | 翻訳済み（75 / 75 文字列） |
| エディター用の文章（`TOOLS`） | 翻訳済み（28 / 28 文字列） |

- 人名・地名・砦名の一覧（`text6`〜`text8`）、拡張パック（DLC）の名前、開発会社名は英語表記のままです。
- ゲームのアップデートで追加・変更された文章は、ツールが対応するまで英語で表示されます（ゲームの動作には影響しません）。
- 翻訳は機械支援を含む有志翻訳です。誤訳・表示崩れの報告は Issues へお願いします。

## 注意事項

- **メモリ使用量**: 日本語の文字をゲーム内で描画するため、メモリ使用量が増えます（1920×1080 で約 200〜400MB。実測ではメインメニューで約 +260MB）。
  4K など非常に高い解像度では、大規模な戦闘でメモリ不足になる可能性があります。不安定な場合は解像度を下げてください。
- **マルチプレイ**: テキストとフォントのみを追加し、ゲームのスクリプトやデータは変更しないため、同期への影響はないと考えていますが、十分な検証はできていません。
- ゲームの不具合報告を公式に送る前に、日本語化を元に戻して再現するか確認してください。
- 本ツールの使用は自己責任でお願いします。

## 変更されるファイル

ゲームフォルダ（`steamapps\common\Field of Glory II Medieval`）に対して:

| 種類 | ファイル |
|---|---|
| 追加 | `Data\Text\*_JPN.TXT`、`Campaigns\*\TEXT*_JPN.TXT` など（日本語テキスト。お使いのゲームの英語ファイルから端末上で生成） |
| 追加 | `Data\Text\TEXT60.TXT` / `TEXT60_JPN.TXT`（言語名「日本語」） |
| 追加 | `System\font_JPN.txt`、`Core\EXTENDED.DAT`（日本語フォント設定・文字セット） |
| 追加 | `Core\ZenAntique-Regular.ttf` ほか日本語フォント 4 種、`Data\UI\Textures\lang_JPN.tga` / `langicon_JPN.tga` |
| 変更 | `Core\LANG.TXT`（`[JPN]` の 1 行を追加） |
| 管理用 | `FoG2MedievalJP_Patch\`（変更記録とバックアップ。元に戻すときに削除されます） |

あわせて `ドキュメント\My Games\FieldOfGloryMedieval\OPTIONS.TXT` のゲーム内言語設定を日本語に切り替え、元に戻す際に元の言語へ戻します。
ログは `%LOCALAPPDATA%\FoG2MedievalJP\logs` に保存されます。

## トラブルシューティング

| 症状 | 対処 |
|---|---|
| 「WindowsによってPCが保護されました」 | 「詳細情報」→「実行」を押す（署名のない個人配布のツールのため表示されます） |
| 「書き込みが許可されていません」 | ツールを右クリックして「管理者として実行」 |
| 「ゲームが起動中です」 | ゲーム（とランチャー）を終了してから実行 |
| 日本語が「MISSING_…」と表示される | ツールで「再適用する」を実行 |
| 元に戻せない・管理ファイルが壊れた | Steam の「ゲームファイルの整合性を確認」を実行後、`FoG2MedievalJP_Patch` フォルダと上表の追加ファイルを削除 |

## ライセンス・権利表記

- **パッチツールのソースコード**: [MIT License](LICENSE)（Copyright (c) 2026 歌うＬＩＮＥ彼氏）
- **翻訳データ**（`translation/`）: [CC BY 4.0](translation/LICENSE.md)。翻訳者が持つ権利の範囲でのみ許諾するもので、原文の権利は権利者に帰属します。
- **フォント**: [SIL Open Font License 1.1](assets/fonts/licenses/)（BIZ UDPGothic / BIZ UDPMincho / Zen Antique。改変せずに同梱）
- 詳細は [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) を参照してください。

Field of Glory II: Medieval は Slitherine Ltd. / Byzantine Games の著作物です。
このリポジトリと配布物には、ゲームのファイルや英語テキストは含まれていません（日本語テキストと、照合用の英語原文のハッシュ値のみを収録し、日本語ファイルは利用者の端末上で生成します）。
権利者から要請があった場合は、速やかに公開を停止します。

## 開発者向け

必要なもの: .NET 10 SDK、PowerShell、Python 3.11 以降（翻訳ツール）

```powershell
# フォントの取得（google/fonts の固定コミットから取得し SHA-256 を検証。publish.ps1 からも呼ばれます）
.\build\fetch-fonts.ps1
# 配布 Zip の作成（dist\ に出力）
.\build\publish.ps1
```

翻訳作業の流れ（英語テキストは自分のゲームから `work\` に抽出され、Git には含まれません）:

```powershell
python tools\fog2jp.py extract "C:\Program Files (x86)\Steam\steamapps\common\Field of Glory II Medieval"
python tools\fog2jp.py batches --only "^Data/"   # 未翻訳文を work\batches に分割（翻訳済みのバッチは残し、続き番号で作成）
# work\out\bNNN.tsv に「番号<TAB>訳文」で翻訳を書く（英語のまま残す文は訳文を「=」にする）
python tools\fog2jp.py ingest; python tools\fog2jp.py build; python tools\fog2jp.py validate
python tools\fog2jp.py stats                       # 翻訳の進み具合
```

- 同じ英文には同じ訳が自動で使われます（翻訳メモリ）。ただし人名・地名の一覧（`Data/Text/text6〜8.txt`）には使いません。
- 同じ英文でも場所によって訳を変えたい場合（例: 言語一覧の「French」＝フランス語、陣営名の「French」＝フランス）は、`translation/overrides.json` に「ファイル → キー → 訳文」で書きます。
- 英語のまま残す文（製品名など）は `translation/keep-english.json` に英文のハッシュ値だけが記録されます。

用語と文体は [docs/style-guide.md](docs/style-guide.md) に従ってください。
