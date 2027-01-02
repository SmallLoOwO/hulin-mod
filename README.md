# Small_Lo 的 Hulin Backrooms RPG 模組

玩家自製的非官方模組，與遊戲作者無關。只需要 BepInEx 5，用遊戲自己的「模組」頁開關。

**[下載模組](https://github.com/SmallLoOwO/hulin-mod/releases/latest)**（每個模組一個 zip，要哪個拿哪個）

| 模組 | 版本 | 內容 | 預設 | 下載 |
|---|---|---|---|---|
| 骰面明細 | 0.2.1 | 戰鬥紀錄列出每顆傷害骰與加成 | 開 | [zip](https://github.com/SmallLoOwO/hulin-mod/releases/download/mods-2027.01.02-2/SmallLo.DiceLog-0.2.1.zip) |
| 等級成長 | 0.2.0 | 多人冒險的升級與傷害調整 | 開 | [zip](https://github.com/SmallLoOwO/hulin-mod/releases/download/mods-2027.01.02-2/SmallLo.Growth-0.2.0.zip) |
| 模組管理器 | 1.2.1 | 主選單左上角的模組清單，看說明、開關模組 | 開 | [zip](https://github.com/SmallLoOwO/hulin-mod/releases/download/mods-2027.01.02-2/SmallLo.ModManager-1.2.1.zip) |
| 白里單騎 | 0.2.0 | 一個人打多人份 | 關 | [zip](https://github.com/SmallLoOwO/hulin-mod/releases/download/mods-2027.01.02-2/SmallLo.LoneWolf-0.2.0.zip) |
| 回合拆分 | 0.1.0 | 相鄰的玩家回合各自選、各自結算 | 關 | [zip](https://github.com/SmallLoOwO/hulin-mod/releases/download/mods-2027.01.02-2/SmallLo.SplitTurns-0.1.0.zip) |

## 骰面明細

![同一組骰子的原版與模組對比](docs/images/dicelog.png)

上：原版。下：開模組，同一組骰子。

究的死亡宣告會把武器和蓄能分開列出，敵人打你的骰子也看得到。只改顯示的紀錄，不改傷害數值。房主開啟，全房都看得到。

## 等級成長

![原版與等級成長的差異](docs/images/growth.png)

只影響多人一般冒險，單人與娛樂模式照原版。敵人的血量、命中、防禦不變。

## 模組管理器

![模組管理器](docs/images/modmanager.png)

主選單左上角多一個模組清單，可以看說明、開關模組。它只改介面，但遊戲一樣把它算進版本比對：多人時要嘛大家都裝同版，要嘛都不裝。

## 白里單騎（測試中）

![白里單騎](docs/images/lonewolf.png)

房裡只有你一人時生效。選角大廳上方的按鈕選 4／6／8 人（預設 8），或選「關」。

- 敵人照 N 人隊伍出現，你每輪有 N 格行動
- 經驗 ×N、硬幣 ×1.4
- 受到的傷害：4 人 ×0.85、6 人 ×0.55、8 人 ×0.25
- 敵人的命中與傷害不再隨你的等級增加
- 倍率是機器人跑整趟冒險定的，還沒經真人實玩

## 回合拆分

![回合拆分](docs/images/splitturns.png)

上：原版（兩格一起亮）。下：開模組（一次只亮一格）。

戰鬥中相鄰的玩家回合不再併成一次選擇，每一格各自選、各自結算。房裡每個人都要裝同一版並開啟。

## 安裝

1. 安裝 [BepInEx 5.4.23.6（x64）](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)。
2. 關閉遊戲，把模組 zip 解壓到遊戲資料夾（`BackroomsRPG.exe` 那層）。
3. 開遊戲，在「模組」頁確認。白里單騎和回合拆分要在這裡開啟後重開遊戲；第一次開啟前可能只顯示 `SmallLo.LoneWolf`、`SmallLo.SplitTurns`。

升級時先刪掉 `BepInEx/plugins/` 裡同名的資料夾再解壓。要移除就刪掉那個資料夾。

## 注意

- 多人時每個人要裝相同的模組、版本與開關狀態。
- 開著模組的一局拿不到記憶碎片、帳號經驗和成就，不列入排行榜。
- 模組是在你登入的帳號上執行的程式，只裝信得過的來源。
- 遊戲更新後，對不上的模組會自行停用。

## 舊框架

這個版本庫裡的原始碼和 0.2.x 的 Release 是舊的沙盒框架，已停用，請不要安裝。它和上面的模組不能裝在一起。
