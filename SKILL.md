---
name: doorbell-kit
description: 常駐、大部分時間在等快捷鍵的 Electron 工具，改成「C# 小門鈴常駐 + Electron 用到才開」。開新的常駐桌面工具、或某個 Electron 工具常駐吃記憶體 / 按下去慢時使用。
---

# doorbell-kit 打法

## 什麼時候用

Electron 工具符合這兩條就套：
1. **常駐**（系統匣、開機啟動），但大部分時間在等使用者按一個鍵。
2. 按下去「當下」要做的事很小：凍住畫面、開始錄音、跳一個輸入框……

不適合：一直有東西顯示在螢幕上的（那段時間本來就不能睡）、按下去就要整個 app 的。

## 實測（DuckShot，2026-12-12）

| | 只有 Electron | 門鈴 |
|---|---|---|
| 平常常駐 | 307 MB | 24 MB（門鈴），Electron 閒置 10 分鐘自己關 |
| 按區域截圖到畫面出現 | 約 1 秒 | 63~86 ms |

## 接線四步

1. **切出「當下那一段」**：按鍵後一定要瞬間完成的事，寫進門鈴（C#，引用 `Doorbell.Core`，截圖類再加 `Doorbell.Region`）。
   其他全部留在 Electron。範本：`template/`。完整例子：DuckShot 的 `doorbell/DuckShotDoorbell`。
2. **門鈴叫醒 app**：`new Waker(appExe).Send("cmd", args...)` = 執行 `App.exe --doorbell=<base64url(JSON {cmd,args})>`（一定要一個開關：App 已在跑時 Chromium 會把開關排到前面、`-1920` 也會被當成開關，分開傳會亂掉）。
   Electron 沒在跑就開起來，在跑就走 `second-instance`。覆蓋層 / 輸入框開著時用 `Queue` + 關掉後 `Flush`。
3. **Electron 端**：複製 `electron/doorbell.js`（頂端留版本）。
   - `parseCommand(argv)` 在啟動和 `second-instance` 都要接。
   - 門鈴模式不註冊快捷鍵、不建托盤（門鈴有自己的托盤）、背景叫醒不跳主視窗。
   - `createIdleQuitter({ minutes: 10, isIdle })`：沒有可見視窗又不忙就自己關。
   - 啟動時 `isDoorbellRunning(exe)` 為 false 就 `startDoorbell(exe)`。
4. **打包**：electron-builder `win.extraResources` 把門鈴放到 `resources/doorbell/`；`build:win` 先建門鈴。

## 地雷

- **兩邊搶快捷鍵**：門鈴模式下 Electron 一個都不能註冊（含「沒註冊到就自我修復重註冊」這種邏輯）。`kit-checks.json` 會抓。
- **覆蓋層開著時叫醒 Electron**：Electron 的視窗（toast 之類）會蓋到覆蓋層上、搶數字鍵。一律排隊、關掉才送。
- **總開關**：settings 裡 `doorbellEnabled: false` 時兩邊都回到原本只有 Electron 的跑法，門鈴出事時有退路。
- **預設快捷鍵**：門鈴與 Electron 的預設值要一樣，不然沒寫設定時兩邊認的鍵不同。
- **DPI**：門鈴 manifest 要 PerMonitorV2，不然高 DPI 螢幕抓到的範圍會錯。
- **第一次按很慢**：.NET 第一次跑要編譯（DuckShot 量到 205 ms），啟動後 2 秒先在畫面外畫一次（Prewarm）就降到 86 ms。
- **.NET**：目標 `net48`（Windows 內建，不用另外裝）；編譯要 .NET 8 SDK，沒有管理員權限可用 `dotnet-install.ps1 -InstallDir %LOCALAPPDATA%\Microsoft\dotnet`。
