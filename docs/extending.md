# 新增模組

適用 Core 0.2.1、Sandbox 0.5.1、GuestMenu 0.2.6、遊戲 build 27624637。

## 最小範例

放在 `src/HulinMyMode/`。專案與安裝資料夾名稱用 `Hulin` 開頭。專案檔照抄 `src/HulinGuestMenu/HulinGuestMenu.csproj`，改掉用不到的參考。

```csharp
using BepInEx;

namespace HulinLab.MyMode
{
    [BepInProcess(GameApi.Process)]
    [BepInDependency(GameApi.Id, "0.2.1")]
    [BepInDependency("local.hulin.sandbox.progress", "0.5.1")]
    [BepInDependency("local.hulin.guestmenu", "0.2.6")]
    [BepInPlugin("local.hulin.mymode", "My Mode", "0.1.0")]
    public sealed class MyModePlugin : BaseUnityPlugin
    {
        void Awake()
        {
            if (!SandboxMode.Active) return; // 原版帳號模式下什麼都不做
            HulinModes.Register("local.hulin.mymode", "我的模式", "0.1.0");
        }
    }
}
```

建置與安裝：

```powershell
. .\dev.ps1
dotnet build src/HulinMyMode -c Release --source "$env:NUGET_PACKAGES"
```

把 DLL 放進遊戲的 `BepInEx/plugins/HulinMyMode/`。

## 交付

用 PR 併入本庫。要放進玩家包，在 `Build-Modules.ps1` 的 `$modEntries` 加上模組 DLL。合併就等於讓這段程式在玩家電腦上執行，請照此標準審查。

## 規則

- ID 用 `local.hulin.` 開頭。房間清單會比對 DLL 與設定，兩端不一致就拒絕加入。
- 修補遊戲方法前，先用 `GameApi.Check(組件路徑, 簽章)` 檢查。缺任何一個就整個模組不啟用。
- Harmony 修補類別裡不要有叫 `Prepare`、`Cleanup`、`TargetMethod` 的自訂方法，整個外掛會停用。
- 不讀寫正式玩家資料。
- `HulinSandbox` 不得引用遊戲、Harmony 或 Netcode。
- 不要把遊戲 DLL 或反編譯內容放進版本庫與發行包。

## 更新後保留開關

玩家的停用清單在 `BepInEx/config/HulinModules.txt`，只記外掛 ID。發布過的模組：ID 不可改；曾可停用（實作 `IRoomOptionalModule`）就要一直保留，否則停用過它的玩家更新後會被限制連線。新模組預設啟用。

## 對外介面

改動下列成員要升該組件版本號。

| 成員 | 組件 | 用途 |
|---|---|---|
| `GameApi.Id`、`Version`、`Process`、`Ready` | HulinCore | 依賴宣告與狀態 |
| `GameApi.Check(path[, signatures])` | HulinCore | 回傳缺少的方法簽章 |
| `HulinModes.Register(id, name, version)`、`Entries` | HulinCore | 模式註冊表 |
| `IRoomOptionalModule` | HulinCore | 房主沒開這個模組時，加入端可暫停它 |
| `DiagnosticText.Symbol`、`Error` | HulinCore | 不含路徑與位址的診斷文字 |
| `SandboxMode.Active` | HulinSandbox | 本次是否為離線沙盒 |

沒有的：通用的自訂角色、道具、敵人註冊介面。

## 驗證

```powershell
.\Build-Modules.ps1
```

