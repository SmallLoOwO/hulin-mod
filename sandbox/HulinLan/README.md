# 兩名本機玩家的 IPv4 測試

HulinLan 以合成資料跑一局。它只依賴 .NET 10 和 HulinProgress，不載入遊戲、使用帳號或讀取遊戲存檔。請在可信任的封閉區網使用。模組標記只供比對版本，沒有提供身分認證或加密。

## 同一台電腦

在工作區根目錄執行 `.\Build-Modules.ps1` 可自動跑完回環測試。手動測試時開兩個 PowerShell 7 視窗，都在工作區根目錄執行。先開房，在顯示 LISTEN 後的 60 秒內加入。

房主 P1

```powershell
. .\dev.ps1
dotnet .\sandbox\HulinLan\bin\Release\net10.0\HulinLan.dll host
```

訪客 P2

```powershell
. .\dev.ps1
dotnet .\sandbox\HulinLan\bin\Release\net10.0\HulinLan.dll join
```

兩邊應有相同對局代號，依序出現 `PATH … 1 left`、`RESULT … 2 clear`、`DONE floor=13 clears=1`。每次只接受一位玩家，完成或拒絕後程序結束。再開房會換一個對局代號。

## 封閉區網的兩台電腦

各自在已安裝 .NET 10 Runtime 的電腦解壓 `dist/HulinLan.zip`。在解壓後的 HulinLan 目錄執行下列命令。把範例中的 192.168.1.20 換成房主本機私有 IPv4，兩邊使用相同 TCP 埠。請勿放到遊戲目錄或設定公網轉發。

```powershell
# 電腦 A
dotnet .\HulinLan.dll host 192.168.1.20 17777 right strike
# 電腦 B
dotnet .\HulinLan.dll join 192.168.1.20 17777 right guard
```

雙方都投 right 才走右路，其他情形走左路。每個 strike 造成 1 點傷害，guard 為 0。右路要 2 點、左路要 1 點。上述範例預期右路失敗。這些規則只供驗證同步，不代表遊戲數值。

- 兩端預設使用記憶體。最後可各自加一個槽名，例如 `demo-a`。會在本機模組槽記錄第 13 層，成功才累計一次通關。同機測試請用不同槽，避免混入舊資料。
- 只接受 127.0.0.1 或私有 IPv4。預設 TCP 17777。未回應、格式錯誤或版本不合就結束，失敗回傳非零。超過 5 秒仍未收到完整一行會逾時。
- HELLO 和 WELCOME 比對協定與合成模組清單，確認 READY 和 START 後才傳操作。房主檢查對局代號、P2 身分及回合。雙方各自在記憶體中防止同局重複結算。最後傳輸或存檔時中斷，兩端仍可能只有一端寫入，沒有跨端交易或斷線續傳。
- 區網驗收時記下雙方版本、主機數、拓撲、命令退出碼與兩端回合及結果。分享前移除 IP、槽名及對局代號。例行建置只測同機回環。
