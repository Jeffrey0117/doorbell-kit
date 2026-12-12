# doorbell-kit + DuckShot 門鈴 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 一個 C# 小門鈴常駐聽快捷鍵、自己完成凍畫面框選複製存檔，其餘才叫醒 Electron；做成 kit，第一個套 DuckShot。

**Architecture:** kit = 兩個 net48 類別庫（Doorbell.Core、Doorbell.Region）+ 零依賴 `electron/doorbell.js` + 範本。
DuckShot repo 新增 `doorbell/DuckShotDoorbell`（引用 kit 原始碼專案），Electron 端用 doorbell.js 認 `--doorbell <cmd>` 指令。

**Tech Stack:** C# / WinForms / .NET Framework 4.8（.NET 8 SDK 編譯）、xUnit、Electron 38、node:test。

**Spec:** `docs/superpowers/specs/2026-12-12-doorbell-kit-design.md`

## Global Constraints

- 目標框架 `net48`，不帶任何 NuGet 執行期依賴（測試專案除外）。
- Per-Monitor V2 DPI（app.manifest），以實體像素擷取。
- 門鈴 idle private < 30 MB；按鍵到覆蓋層可見 < 150 ms（1080p）。
- 檔名 `Dukshot-<ISO 時間把 : 和 . 換成 ->.png`，與 DuckShot `writeScreenshotFile` 相同。
- `doorbellEnabled === false` → DuckShot 完全照舊。
- 覆蓋層開著時不送任何指令給 DuckShot；關掉後才送最後一張 `saved`。
- 門鈴 mutex 名稱 `Local\doorbell-<appId>`；DuckShot 的 appId = `duckshot`。

## Review Focus

1. 多螢幕、不同 DPI：游標在副螢幕（150%）按鍵 → 覆蓋層蓋滿那個螢幕、框到哪抓到哪（Task 3 的 `ScreenGeometry` 測試）。
2. settings.json 被 DuckShot 寫到一半（不完整 JSON）→ 門鈴沿用上一份設定，不崩潰（Task 2 測試）。
3. 快捷鍵字串格式不認得（例如 `Super+X`、空字串）→ 跳過那一個、log，其餘照註冊（Task 2 測試）。
4. 存檔資料夾不存在或沒權限 → 退回 `%USERPROFILE%\Pictures\DuckShot`，仍有複製到剪貼簿（Task 5 測試）。
5. DuckShot 沒裝在預期位置（開發版）→ 門鈴用自己所在資料夾往上找 `DuckShot.exe`，找不到就只 log，不崩（Task 5 測試）。

---

### Task 1: kit repo 骨架 + Electron 端 doorbell.js

**Files:**
- Create: `doorbell-kit/electron/doorbell.js`, `doorbell-kit/electron/doorbell.test.js`, `doorbell-kit/package.json`, `README.md`, `.gitignore`

**Interfaces:**
- Produces: `parseCommand(argv: string[]) -> { cmd: string, args: string[] } | null`（找 `--doorbell` 後面的字）；
  `isDoorbellRunning(exePath: string) -> boolean`（執行 `<exe> --ping`，結束碼 0 = 在）；
  `createIdleQuitter({ minutes, isIdle: () => boolean, quit: () => void, now?, setInterval? }) -> { start(), stop(), touch() }`（每分鐘檢查，距上次 touch 超過 minutes 且 isIdle() 才 quit）。

- [ ] Step 1: 測試 `parseCommand(['x.exe','--doorbell','ocr','a.png','1','2','3','4'])` → `{cmd:'ocr',args:['a.png','1','2','3','4']}`；沒有 `--doorbell` → `null`；`--doorbell` 在最後 → `null`。
- [ ] Step 2: 測試 idle quitter：minutes=10，假時鐘走 9 分不 quit、走 11 分且 isIdle 為 true 才 quit 一次；isIdle false 不 quit；touch 後重新計時。
- [ ] Step 3: 跑 `node --test electron/` 確認紅，實作，確認綠。
- [ ] Step 4: `git init`、commit `feat: doorbell.js electron side`。

### Task 2: Doorbell.Core（設定、快捷鍵、叫醒、單一實例、系統匣）

**Files:**
- Create: `dotnet/Doorbell.Core/{Doorbell.Core.csproj, Hotkey.cs, HotkeyWindow.cs, AppSettings.cs, Waker.cs, SingleInstance.cs, SelfRestart.cs, Autostart.cs, Log.cs}`
- Test: `dotnet/Doorbell.Tests/{Doorbell.Tests.csproj, HotkeyParseTests.cs, AppSettingsTests.cs, WakerTests.cs}`

**Interfaces:**
- `Hotkey.TryParse(string accel, out Hotkey hk) -> bool`：認 Electron accelerator 的 `Ctrl/Control/CommandOrControl, Shift, Alt, Super/Win` + 字母、數字、F1–F24、PrintScreen；回傳 `Modifiers`(uint, MOD_*) 與 `Key`(Keys)。
- `HotkeyWindow : NativeWindow`：`bool Register(Hotkey hk, Action onPress)`、`void UnregisterAll()`（RegisterHotKey，MOD_NOREPEAT）。
- `JsonSettingsFile(string path)`：`Dictionary<string,object> Current`、`event Action Changed`；讀失敗保留上一份；FileSystemWatcher + 200 ms debounce。JSON 用 `System.Web.Script.Serialization.JavaScriptSerializer`（net48 內建）。
- `Waker(string appExe)`：`void Send(string cmd, params string[] args)`（`Process.Start(appExe, "--doorbell " + 引號處理後的參數)`；exe 不存在 → Log、不丟例外）；
  `Queue(string cmd, params string[] args)` + `Flush()`：只保留同 cmd 最後一筆。
- `SingleInstance.TryAcquire(string appId) -> bool`；`--ping` 模式：mutex 已被持有就結束碼 0，否則 1。
- `SelfRestart.Install(string logPath)`：未處理例外 → log → 重啟自己；`%TEMP%\doorbell-<appId>-crashes.txt` 記時間，一分鐘內第 3 次就不重啟。
- `Autostart.Set(string appId, string exePath, bool on)`：HKCU\...\Run 的 `Doorbell-<appId>`。

- [ ] Step 1: 測試 `Hotkey.TryParse("Shift+T")` → MOD_SHIFT + Keys.T；`"Alt+PrintScreen"` → MOD_ALT + Keys.PrintScreen；`"CommandOrControl+Shift+5"` → MOD_CONTROL|MOD_SHIFT + D5；`"Super+X"` → MOD_WIN + X；`""`、`"Shift+"`、`"Foo+T"` → false。
- [ ] Step 2: 測試 `JsonSettingsFile`：寫入合法 JSON → Current 有值；再寫入 `{"shortcuts":` 半截 → Current 仍是上一份。
- [ ] Step 3: 測試 `Waker.Queue("saved","a")`、`Queue("saved","b")`、`Flush()` 只送 `b` 一次（用可注入的 `Action<string,string> start`）；exe 不存在 → 不丟例外。
- [ ] Step 4: `dotnet test` 紅 → 實作 → 綠，commit `feat: Doorbell.Core`。

### Task 3: Doorbell.Region（凍畫面 + 框選覆蓋層）

**Files:**
- Create: `dotnet/Doorbell.Region/{Doorbell.Region.csproj, ScreenGrab.cs, ScreenGeometry.cs, Selection.cs, RegionOverlay.cs, Toolbar.cs}`
- Test: `dotnet/Doorbell.Tests/{SelectionTests.cs, ScreenGeometryTests.cs}`

**Interfaces:**
- `ScreenGrab.CaptureScreenUnderCursor(bool includeCursor) -> (Bitmap image, Rectangle bounds)`：`Screen.FromPoint(Cursor.Position)`，實體像素 `Graphics.CopyFromScreen`。
- `ScreenGrab.CaptureForegroundWindow() -> (Bitmap, Rectangle)`：`DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` 的範圍再 CopyFromScreen。
- `Selection`（不可變 struct）：`FromDrag(Point a, Point b)`、`Move(dx,dy, Size bounds)`、`Resize(Handle h, dx, dy, Size bounds)`（最小 10×10、不出界，規則照 capture.html `adjustSelection`）、`HitTest(Point p) -> Handle?`（角/邊 12 px 控制點、內部 = Move）。
- `RegionOverlay(Bitmap frozen, Rectangle bounds, Action<RegionAction, Bitmap crop, Rectangle screenRect> onAction)`：無邊框、TopMost、蓋滿 bounds、雙緩衝；暗幕 rgba(0,0,0,0.5)、框線 #0080ff 2px、8 個白底藍框 12px 控制點、尺寸提示（Consolas 12px 黑底）、橘色全螢幕十字線 rgba(245,158,30,0.55)；
  `RegionAction` = Copy, Save, Upload, Continue, Ocr, Cancel；鍵：Esc、Enter=Save、Ctrl+C/1=Copy、2=Save、3=Upload、4=Continue、5=Ocr；右鍵：有選取→清除，沒選取→關閉；
  `void Refreeze(Bitmap newFrozen)` 給連續截圖用。
- `Toolbar`：六顆按鈕（複製/儲存/上傳/繼續/文字/取消），黑底圓角，擺在選區下方、放不下放上方、再不行放內側。

- [ ] Step 1: Selection 測試：FromDrag((50,60),(10,20)) → (10,20,40,40)；Resize(BottomRight,-100,-100) 最小 10×10；Move 超出右邊界被夾住；HitTest 角落回對應 Handle、中央回 Move、外面回 null。
- [ ] Step 2: ScreenGeometry 測試：螢幕 bounds (1920,0,2560,1440)、overlay 座標 (100,50,200,100) → 螢幕座標 (2020,50,200,100)（給 OCR 用）。
- [ ] Step 3: 紅 → 實作 → 綠；RegionOverlay 用手動 smoke：`Doorbell.Region.Demo`（不提交到 release）開一次、看得到、Esc 關掉。commit `feat: Doorbell.Region overlay`。

### Task 4: kit 範本、SKILL.md、kit-checks.json

**Files:**
- Create: `template/Program.cs`, `template/App.csproj`, `template/app.manifest`, `SKILL.md`, `kit-checks.json`; Modify: `README.md`

- [ ] Step 1: 範本 = 最小門鈴（一個快捷鍵 → `Waker.Send("show")`），`dotnet build template` 成功。
- [ ] Step 2: SKILL.md：何時用（常駐、大部分時間在等使用者按鍵的 Electron 工具）、怎麼接（四步）、地雷（覆蓋層開著別叫醒、總開關、門鈴在時 Electron 不註冊快捷鍵）。
- [ ] Step 3: kit-checks.json：`globalShortcut.register` 出現在有 `doorbell.js` 的專案但沒包在 `!doorbell` 判斷裡 → 警告。
- [ ] Step 4: commit、建 GitHub repo `Jeffrey0117/doorbell-kit`（公開）、push、登錄 kit-kit registry。

### Task 5: DuckShotDoorbell（DuckShot repo）

**Files:**
- Create: `duckshot/doorbell/DuckShotDoorbell/{DuckShotDoorbell.csproj, Program.cs, DuckShotSettings.cs, SaveFile.cs, Actions.cs, app.manifest, icon.ico}`
- Test: `duckshot/doorbell/DuckShotDoorbell.Tests/{DuckShotSettingsTests.cs, SaveFileTests.cs, AppLocatorTests.cs}`
- 引用 kit：`git submodule` 太重，**我的決定**：csproj 用 `<ProjectReference>` 指向 `..\..\..\doorbell-kit\dotnet\...`（同一個 Desktop\code 底下），CI 不跑 C#。

**Interfaces:**
- `DuckShotSettings.From(Dictionary<string,object>) -> { string Region, Fullscreen, Window; bool HotkeysEnabled; string SaveDirectory; bool HideCursor; bool DoorbellEnabled }`（`shortcuts` 是字串化 JSON 時要再 parse 一次——實測 settings.json 就是這樣）。
- `SaveFile.FileName(DateTime utc) -> string`、`SaveFile.ResolveDir(string configured) -> string`（不存在/無權限 → `%USERPROFILE%\Pictures\DuckShot`）。
- `AppLocator.FindDuckShotExe(string doorbellDir) -> string|null`（往上三層找 `DuckShot.exe`）。
- Program：單一實例 `duckshot`；`--ping`；`doorbellEnabled==false` → 直接結束；註冊三個快捷鍵；系統匣（開啟 DuckShot / 設定 / 開機啟動 勾選 / 結束）；
  Copy → 剪貼簿 PNG + DIB；Save → 寫檔 + 剪貼簿 + Queue("saved", path)；Upload/Ocr → 暫存 `%TEMP%\duckshot-doorbell\<guid>.png` + Queue；覆蓋層關閉 → Flush；
  每次按鍵記 `[perf] key->visible <ms>` 到 `%LOCALAPPDATA%\Dukshot\doorbell.log`。

- [ ] Step 1: 測試 settings：用實際 settings.json 的形狀（shortcuts 為字串）→ Region "Shift+T"、Fullscreen "PrintScreen"、Window "Alt+PrintScreen"；缺 hideCursor → true；缺 doorbellEnabled → true。
- [ ] Step 2: 測試 `FileName(2026-12-12T14:49:36.123Z)` → `Dukshot-2026-12-12T14-49-36-123Z.png`；ResolveDir 不存在路徑 → Pictures\DuckShot。
- [ ] Step 3: 測試 AppLocator：暫存資料夾 `a/resources/doorbell/` 與 `a/DuckShot.exe` → 找到；找不到 → null。
- [ ] Step 4: 紅 → 實作 → 綠；commit `feat(doorbell): DuckShot 門鈴`。

### Task 6: DuckShot Electron 端接門鈴

**Files:**
- Create: `duckshot/src/lib/doorbell.js`（從 kit 複製，頂端註明來源與版本，照 kit 生態「程式複製」慣例）
- Modify: `duckshot/src/main.js`（initialize、registerGlobalShortcuts、createTray、second-instance、新增 handleDoorbellCommand）、`package.json`（build.extraResources 放 `doorbell/bin/DuckShotDoorbell.exe` → `resources/doorbell/`；新增 `build:doorbell` script 並在 `build:win` 前跑）
- Test: `duckshot/tests/doorbellCommands.test.js`

**Interfaces:**
- `handleDoorbellCommand({cmd,args})`：`saved <path>` → showSortToast + 通知主視窗 capture-completed；`upload <png>` → 走既有上傳、結果開小視窗顯示網址並複製；`ocr <png> x y w h` → openOcrResultWindow；`show` → focusMainWindow；`settings` → 開設定；`quit` → app.quit。
- 門鈴模式（`doorbellEnabled!==false` 且門鈴 exe 存在）：不 registerGlobalShortcuts、不 createTray、不 prewarmCaptureWindow；啟動時門鈴沒在跑就 spawn（detached）；idle quitter 10 分鐘、isIdle = 沒有可見視窗且 !isBusy()；`--doorbell` 冷啟動時主視窗不自動顯示（除了 show/settings）。

- [ ] Step 1: 測試 handleDoorbellCommand 的路由（注入假的 app 方法）：每個 cmd 叫到對的方法、未知 cmd 不丟例外。
- [ ] Step 2: 紅 → 實作 → 綠；全部測試（現有 52 個）照過。
- [ ] Step 3: commit `feat: 接 doorbell-kit`。

### Task 7: 實機驗收 + 發版

- [ ] Step 1: `npm run build:win`；確認 asar 外有 `resources/doorbell/DuckShotDoorbell.exe`。
- [ ] Step 2: 安裝（同一個指令區塊：關舊 DuckShot → /S 安裝 → 開回來）。
- [ ] Step 3: 量：門鈴 idle private；按 Shift+T 的 `[perf] key->visible`；框選 1 複製、2 存檔不產生 DuckShot 程序以外的新程序（存檔後才叫醒）；3、5 叫醒成功；連按 50 次後門鈴記憶體回到 idle ± 10 MB；DuckShot 閒置 10 分鐘後關掉。
  （按鍵模擬用 `SendInput` 小工具或 PowerShell `[System.Windows.Forms.SendKeys]`；框選用 `mouse_event`。）
- [ ] Step 4: `doorbellEnabled:false` 測一次：DuckShot 自己聽快捷鍵，照舊。
- [ ] Step 5: 版本 1.3.0、release、更新 memory、寫規則 `myclaudeset/rules/desktop-doorbell.md` 並在 infra 索引加一行，push。
