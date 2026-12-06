# 翻訳スタイルガイド・用語集

Field of Glory II: Medieval（中世ヨーロッパ・中東の戦術級ウォーゲーム）の日本語訳の方針です。

## 文体

| 種類 | 文体 | 例 |
|---|---|---|
| ボタン・見出し・ラベル・項目名 | 体言止め・簡潔 | 「戻る」「ゲーム終了」「部隊情報」 |
| ツールチップ・ヘルプ・操作説明・確認メッセージ | です・ます調 | 「この部隊は移動できません。」 |
| 歴史解説・シナリオ説明・ブリーフィング | だ・である調 | 「1213年、アラゴン王ペドロ2世は……進軍した。」 |

- 直訳より、日本のウォーゲーム・歴史ゲームとして自然な表現を優先する。
- 原文が文の断片（前後に別の文字列や数値が連結されるもの）の場合は、連結しても不自然にならない形にする（無理な語順変更はしない）。
- 文字数: 日本語は英語より短くなりやすいが、ボタン等の短い項目は特に簡潔にする。

## 表記

- 句読点は全角「、」「。」。感嘆符・疑問符は全角「！」「？」。
- **ASCII の二重引用符 `"` は使用禁止**（ゲームのファイル形式で使えない）。引用は「」、二重引用は『』。
- 括弧は全角（）。ただし原文の数式的な括弧や記号はそのままでもよい。
- 数字は半角。年号は「1213年」、世紀は「13世紀」。
- 単位・略語（AD, BC, POA, VP など）は必要に応じて残す。AD は基本的に省略または「年」に置換（例: 1200-1319 AD → 1200～1319年）。
  - 範囲の「～」（全角チルダ）や「－」はそのまま書いてよい。タイトル用フォントに無い字形なので、パッチ適用時に「〜」「−」へ自動で置き換わる。
- 長音・中黒: 「ー」「・」は全角。
- 日本語の文中に半角スペースを入れない。ゲームは半角スペースの位置で優先的に改行するため、「a) 敵兵力…」のように書くと「a)」だけが1行になる（「a）敵兵力…」と書く）。
- 拡張パック（DLC）名などの製品名は英語のまま残す（訳文に「=」と書く）。
- 「English」「French」などは陣営名としても使われるため、翻訳メモリには国名（イングランド、フランス）を入れ、言語一覧（`IDS_LANG_*`）の「英語」「フランス語」は `translation/overrides.json` で指定する。

## 必ず保持するもの

- `%d` などの書式指定子（順序も原文どおり。日本語の語順のために入れ替えない）
- `~`（改行。位置は日本語として自然な位置に調整してよいが、個数は原文と同じ）
- `<img = left_mouse.dds>` などの山括弧タグ（そのまま。スペースも変えない）
- 先頭・末尾の空白（原文が空白で始まる/終わる場合は同様にする）

## 固有名詞

- 人名・地名は原則カタカナ（慣用の日本語表記があればそれを使う）。例: Richard the Lionheart → 獅子心王リチャード、Saladin → サラディン、Constantinople → コンスタンティノープル
- 国・勢力名: German (Imperial) → ドイツ（帝国）、Low Countries → 低地諸国、Byzantine → ビザンツ、Ottoman → オスマン、Mongol → モンゴル、Hungarian → ハンガリー、Bohemian → ボヘミア、Norwegian → ノルウェー、Crusader → 十字軍、Teutonic Order → ドイツ騎士団
- 王朝・称号: King → 王、Emperor → 皇帝、Sultan → スルタン、Duke → 公、Count → 伯、Khan → ハン

## 用語集（ゲーム用語）

| 英語 | 日本語 |
|---|---|
| unit / units | 部隊 |
| turn | ターン |
| general / commander | 将軍 / 指揮官 |
| C-in-C (Commander-in-Chief) | 総大将 |
| troop commander / field commander / army commander | 部隊指揮官 / 野戦指揮官 / 軍指揮官 |
| ally / allied | 同盟軍 / 同盟 |
| army / force | 軍 / 兵力 |
| cohesion | 結束 |
| Steady / Disrupted / Fragmented / Routed | 安定 / 動揺 / 崩壊寸前 / 敗走 |
| rout / routing | 敗走 |
| rally | 立て直し |
| break off | 離脱 |
| charge | 突撃 |
| impact (combat phase) | 衝突 |
| melee | 白兵戦 |
| shooting / missile | 射撃 / 飛び道具 |
| POA (Points of Advantage) | 優位点（POA） |
| evade | 回避 |
| pursue / pursuit | 追撃 |
| flank / rear | 側面 / 背面 |
| zone of control | 支配領域 |
| line of sight | 視線 |
| action points (AP) | 行動ポイント（AP） |
| victory points / victory conditions | 勝利ポイント / 勝利条件 |
| deployment | 配置 |
| skirmish / skirmishers | 散兵戦 / 散兵 |
| light foot / medium foot / heavy foot | 軽歩兵 / 中装歩兵 / 重装歩兵 |
| foot / mounted | 歩兵 / 騎乗 |
| cavalry / light horse | 騎兵 / 軽騎兵 |
| knights / sergeants | 騎士 / 従士 |
| men-at-arms | 重装兵 |
| dismounted | 下馬 |
| lancers | 槍騎兵 |
| horse archers | 騎馬弓兵 |
| archers / longbowmen / crossbowmen | 弓兵 / 長弓兵 / 弩兵 |
| spearmen / pikemen / halberdiers | 槍兵 / 長槍兵 / 斧槍兵 |
| javelinmen / slingers | 投槍兵 / 投石兵 |
| artillery / bombards / handgunners | 砲兵 / 射石砲 / 手銃兵 |
| war wagon / wagon | 戦闘馬車 / 荷馬車 |
| camp / baggage | 野営地 / 輜重 |
| Unprotected / Protected / Armoured / Heavily Armoured | 無防備 / 軽装甲 / 重装甲 / 超重装甲 |
| Raw / Average / Superior / Elite | 新兵 / 標準 / 熟練 / 精鋭 |
| Offensive / Defensive (spearmen) | 攻勢 / 守勢 |
| terrain: open / rough / difficult | 開けた地形 / 荒れ地 / 難地形 |
| forest / marsh / river / hill / village / fields / enclosed fields | 森 / 湿地 / 川 / 丘 / 村 / 畑 / 囲い地 |
| field fortifications / stakes | 野戦築城 / 杭 |
| campaign / scenario / battle | キャンペーン / シナリオ / 戦闘 |
| custom battle / quick battle / epic battles | カスタム戦闘 / クイックバトル / 大会戦 |
| multiplayer / lobby / challenge | マルチプレイ / ロビー / 挑戦 |
| save / load | セーブ / ロード |
| settings / options | 設定 / オプション |
| editor | エディター |
| tutorial | チュートリアル |
| difficulty | 難易度 |
