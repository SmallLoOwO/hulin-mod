# 模組沙盒與選用進度

HulinSandbox 0.5.0 依賴 HulinCore 0.2.0 以上，HulinGuestMenu 0.2.3 另依賴兩者。遊戲修補全部在 HulinGuestMenu。建置後執行 `.\tests\Test-UnityFixture.ps1 -Case pair` 可自動跑兩個無畫面 Unity 程序。另可用 [獨立 IPv4 原型](HulinLan/README.md) 測試兩台電腦。

隔離的定義是主帳號與沙盒帳號不混用，不是完全離線。遊戲仍由 Steam 啟動，Steam 層照原版運作。不使用 VMware。一般啟動（Doorstop 關閉）不啟用任何模組。正式資料與雲端均不匯入。自訂統計及沙盒暱稱與主頭像預設存進模組自己的 `default` 槽位，重開遊戲和更新模組後保留；自動測試與離線合成場景不寫檔。不是完整冒險續玩。

## 從工作區根目錄操作（PowerShell 7）

```powershell
. .\dev.ps1
dotnet build src/HulinSandbox -c Release
.\sandbox\Test-Rules.ps1
.\sandbox\Test-Progress.ps1
.\sandbox\Invoke-Rules.ps1 -Floor 9 -Node elite -Roll 64 -Slot demo
.\sandbox\Invoke-Rules.ps1 -Floor 13 -Node boss -Cleared -Slot demo
Get-Content "$env:LOCALAPPDATA\HulinModLab\progress-v1\slot-demo.json"
```

最後三行為選用範例，會保存模擬結果。每次指定 -Cleared 都算一次新通關，僅接受樓頂。槽名限 1 到 32 個小寫英文字母、數字、連字號與底線。Schema 1 記錄 LastFloor、BestFloor、ClearedRuns。覆寫前保留上一版 .bak，損壞時拒絕寫回。模擬器和外掛共用槽目錄，請選不同名稱以免混用。

## BepInEx 入口

HulinSandbox.dll 與 HulinProgress.dll 需配套。外掛識別 --hulin-sandbox 及選用 --hulin-slot=demo。HulinSandbox.dll 不引用遊戲組件，所以也能在合成測試場景載入；它只管模式狀態，不套用任何遊戲修補。

帶 --hulin-sandbox 時，HulinGuestMenu 0.2.5 在遊戲自己的 Awake 之前把 Profile 設為唯讀、強制訪客、打開 CloudApi.Offline，並解除訪客的 IP 房間限制。沙盒訪客在記憶體中取得等級 30 以上、99999 記憶碎片，以及一般上架角色、天賦與自訂配裝選項（作者專屬與限定角色除外），關閉遊戲即重置；沙盒中不會解鎖 Steam 成就。它鎖定三份遊戲組件的 SHA-256。配套的 HulinGuard 會在沙盒修補未就緒時終止該程序。若載入器或保護外掛本身未載入，這項保護就無法執行。遊戲事件仍未接進進度統計。**已通過 Steam build 27624637 單人主選單驗收。** 

## 遊戲端驗收條件

- 啟動讀檔已由外掛處理：它在遊戲 Awake 之前設 Profile.ReadOnly，遊戲的 Profile.Save 第一個檢查就是它。0.2.1 同時以空白訪客替代 Profile.Load，不開啟玩家檔案，實機只比對檔名、大小和修改時間。
- 不變更正式登入、權限或上報機制。訪客模式本身不存檔、不上傳；CloudApi.Offline 是作者為離線版預留的總開關。
- 以合成資料驗證選單、開局、勝敗、退出、異常中止及重開。不讀寫正式檔案，除明確選用的模組槽與備份外，不留進度、偏好、復原檔或待傳紀錄。確認日誌無測試狀態。無槽位時再次進入為全新狀態。

## 區網房間與握手

GuestMenu、Guard 0.2.6 搭配 Core 0.2.1 和 Sandbox 0.5.1。IP 面板從本機回環和 7777 開始，房名空白，公開選項關閉，這些設定只留在記憶體。公開選項無法取代網路存取控制。

1. 開房與加入都先查離線訪客、唯讀與空白 CloudTag。以當下已載入的 BepInEx 外掛建立清單，排除 LoadProbe、LiveProbe。每項包含 ID、版本、檔案摘要及可暫停標記。自家模組把設定納入摘要，第三方只比對版本及 DLL。另比對 HulinProgress。清單限 900 個 ASCII 字元，加入載荷限 1024 位元組。沒有暱稱、頭像、槽名、路徑或設定原文。
2. 加入者送出遊戲版本、空白帳號欄、第一層、空白解鎖表、v3 清單和一次性識別碼。房主先比對模組，再由遊戲檢查版本、座位和內容。缺少、多出、版本不同、檔案或設定不同會分別列出，訊息過長以省略號結尾。舊協定不能混用。
3. 房主在 welcome 回傳清單。加入者核對來源、識別碼和清單後，依房主清單暫停多出的自家選配模組，再回 ack。房主回 ready。ack 和 ready 都帶有識別碼及房主清單摘要。五秒未確認就中止。確認前延後角色表、進房與頭像佇列，篩選遊戲收發。
4. 選配外掛須有 local.hulin. 前綴並在外掛類別實作 IRoomOptionalModule。SuspendForRoom 必須同步解除自己的修補，ResumeAfterRoom 須能還原部分失敗的暫停。斷線、逾時或離房依反序還原，還原失敗須重開遊戲。核心、守衛、沙盒與訪客整合不能暫停。第三期尚未實作介面，0.6.1 多出時可在「模組管理」停用再重開。第三方模組不自動停用。
5. 協定用於相容性檢查，無法驗證對方真實身分或防止刻意偽裝。獨立 TCP 原型和合成場景仍使用第一版。

## 沙盒暱稱與主頭像

GuestMenu 0.2.2 使用原本主選單的「你的名字」及「更換頭貼」。修改名字後結束編輯即可套用，清空會恢復「訪客」。頭貼以第 0 格為主頭像，保留遊戲原有的選圖、編碼和停用限制。其他外觀格不跨啟動保存。

- 只有在記憶體訪客已建立、唯讀啟用、CloudApi.Offline 為 true、CloudRequired 與 CloudReady 均為 false，且尚未進房時，才載入或修改本機身分。選圖結束時再次檢查。
- 沒指定槽位時用 `default`；帶 `--hulin-test=` 的自動測試和合成場景仍只用記憶體。`--hulin-slot=demo` 換成別的槽位。暱稱與主頭像獨立保存在 %LOCALAPPDATA%\HulinModLab\progress-v1\slot-demo.identity.json，統計留在 slot-demo.json。槽位名稱會出現在 Steam 啟動日誌，請用不含個人資料的代號。
- 身分檔只含 Schema、Name、Avatar。頭像是遊戲編碼的 JPEG，以 Base64 寫入本機 JSON，未加密。沒有匯入原帳號、裝置頭像、票證、房間或雲端佇列。讀取失敗時改用記憶體，保留原檔。
- 遊戲內離線指訪客未接入遊戲帳號雲端，Steam 仍正常運作。角色表會帶入玩家使用的暱稱，0.2.3 將傳送時機延到雙向確認完成後。沙盒在連線工作階段會略過讀取用來傳送的本機頭像位元組，尚未雙人驗證。
- 本機儲存選項由支援此版本的外掛處理。驗收腳本使用合成資料並自動結束遊戲，請勿把測試探針當作日常外掛。
