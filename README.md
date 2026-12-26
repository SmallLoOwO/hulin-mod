# Hulin Mod

Hulin Backrooms RPG 的非官方模組，與遊戲作者無關。由 Steam 啟動遊戲，開啟模組時使用遊戲內建的離線訪客，和你的正式帳號資料分開；關閉模組時不做任何修補。

支援 Steam build `27624637`（Windows x64）。遊戲更新後模組會在讀取存檔前停止。

沙盒訪客在記憶體中取得等級 30 以上、99999 記憶碎片，以及一般上架角色、天賦與自訂配裝選項（作者專屬與限定角色除外），關閉遊戲即重置；沙盒中不會解鎖 Steam 成就。

## 內容

- 核心、離線訪客沙盒、模組管理、區網房間相容性檢查

## 下載

從 [Releases](https://github.com/SmallLoOwO/hulin-mod/releases) 取得 `HulinMod-0.2.6-win-x64.zip`，安裝方式見 [玩家操作](docs/PLAYER.md)。

## 建置

需要 PowerShell 7、.NET SDK 10、本機安裝的遊戲。SDK 解壓到 `.tools`（`dotnet.exe` 在其根目錄），[BepInEx 5.4.23.6 win x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) 解壓到 `.tools/Bep5`。

```powershell
.\Build-Modules.ps1
```

產出 `dist/HulinMod-0.2.6-win-x64.zip`。

安裝與開關見 [玩家操作](docs/PLAYER.md)，寫新模組見 [新增模組](docs/extending.md)。

版本庫不含任何遊戲檔案。
