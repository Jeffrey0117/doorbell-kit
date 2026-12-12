# doorbell-kit 設計（2026-12-12）

## 為什麼

Jeff 自己做的常駐 Electron 工具，大部分時間都在等一個快捷鍵，卻整包一直開著：
DuckShot 306 MB、懶拍 Overlay 284 MB、SpeakSlow 520 MB（2026-12-12 實測 private）。
DuckShot 又因為 Electron 抓螢幕要約 1 秒，而且 Chromium 的擷取曾每次漏 21 MB（v1.2.9 修）。

做法（Jeff 核准）：**門鈴**。一個很小的 C# 程式常駐聽快捷鍵，
把「按下去當下一定要瞬間完成」的那一段自己做完；其他事才叫醒 Electron，Electron 閒置就自己關。
Jeff 的要求：做成 kit，以後開 Electron 常駐工具直接套這套，不再重來。

## 目標

- DuckShot 平常常駐只剩門鈴：idle private 記憶體 < 30 MB（實測）。
- 按區域截圖鍵到看到凍住的畫面 < 150 ms（實測，1080p）。
- 最常用的「框選 → 複製 / 存檔」全程不叫醒 Electron。
- 上傳、文字辨識、存檔後的分類 toast、主視窗、設定：叫醒 DuckShot 做，功能與今天一樣。
- kit 可套到下一個 app：門鈴核心、Electron 端小工具、範本、SKILL.md、規則都在 kit 裡。

## 不做（這一輪）

- Mac / Linux（Jeff 的工具都只發 Windows）。門鈴缺席時 DuckShot 照舊自己聽快捷鍵，所以別的平台不受影響。
- 懶拍 Overlay、SpeakSlow 的門鈴（kit 要能接它們，但這輪不改它們）。
- 標註功能（DuckShot 現在也沒有）。

## 反目標（做了也算失敗）

- 框選手感比現在差（慢、閃、DPI 錯位、多螢幕抓錯螢幕）。
- 門鈴或 DuckShot 有一邊沒開時，快捷鍵沒反應。
- 兩邊同時搶同一個快捷鍵。

## 方案（Jeff 選 C#）

| | 常駐 | 框選順不順 | 代價 |
|---|---|---|---|
| Rust 小程式自己畫 | 2~10 MB | 要自己處理重畫 | 工具鏈有，但畫面要從零寫 |
| Rust + 按下去才開 WebView2 沿用 capture.html | 2~10 MB | 多等 0.3~0.5 s | 等瀏覽器的問題又回來 |
| **C# WinForms（.NET Framework 4.8）** | 15~25 MB | ShareX 證明可以很順 | 選這個 |

選 C# 的理由（Jeff 定）：ShareX 這類 C# 截圖工具順；.NET Framework 4.8 是 Windows 內建，安裝檔只多幾百 KB；
vibe coding 時代維護哪種語言差不多。

## 架構

```
doorbell-kit/
  dotnet/Doorbell.Core/       C# 類別庫（net48）：快捷鍵、單一實例、叫醒 app、系統匣、設定檔監看、開機自動啟動
  dotnet/Doorbell.Region/     C# 類別庫（net48）：凍住螢幕 + 全螢幕框選覆蓋層（可給別的 app 用，例如懶拍的截圖上牆）
  electron/doorbell.js        Electron 端（零依賴）：認門鈴交來的指令、閒置自己關、門鈴在時不註冊快捷鍵
  template/                   新 app 的門鈴範本（Program.cs + csproj）
  SKILL.md, README.md, kit-checks.json
apps/duckshot/ 不放在 kit 裡：DuckShot 的門鈴程式放 DuckShot repo 的 doorbell/，引用 kit 的兩個庫。
```

### 門鈴 ↔ Electron 怎麼溝通

- 叫醒 = 執行 `DuckShot.exe --doorbell <指令> [參數]`。Electron 沒在跑就開起來讀 argv；
  已在跑就走 Electron 的 `second-instance`（DuckShot 已有 `requestSingleInstanceLock`）。不需要額外管道。
- Electron 怎麼知道門鈴在：門鈴開著時持有具名 mutex `Local\doorbell-<appId>`；Electron 端用一個小檢查
  （開不了同名 mutex 就是有人持有）。**我的決定**：檢查用 `doorbell.exe --ping` 的結束碼，避免 Electron 端要原生模組。
- 門鈴在：Electron 不註冊擷取快捷鍵、不建系統匣圖示、沒有可見視窗而且不忙就在 N 分鐘後自己關（預設 10）。
- 門鈴不在：Electron 行為與今天完全一樣。

### DuckShot 門鈴做什麼

讀 `%LOCALAPPDATA%\Dukshot\settings.json`（electron-store 的檔，DuckShot 寫、門鈴讀並監看變更；`hideCursor` 沒寫時當 true）：
`shortcuts`（region / fullscreen / window）、`saveDirectory`、`hideCursor`、`highDpiCapture`。

| 快捷鍵 | 門鈴自己做 | 叫醒 DuckShot |
|---|---|---|
| 區域（預設 Shift+T） | 凍住游標所在螢幕、框選（拖曳、8 向調整、尺寸提示、工具列、十字準星） | 見下 |
| 　1 / Ctrl+C 複製 | PNG 放剪貼簿，關覆蓋層 | 不叫 |
| 　2 / Enter 存檔 | 寫檔（檔名 `Dukshot-<ISO 時間>.png`，同 DuckShot）+ 複製 | `--doorbell saved <路徑>`（分類 toast、圖庫更新） |
| 　3 上傳 | 存暫存 PNG | `--doorbell upload <png>` |
| 　4 繼續 | 存檔 + 重新凍住、繼續框選 | 每張存完都送 `saved` |
| 　5 文字 | 存暫存 PNG | `--doorbell ocr <png> <x> <y> <w> <h>` |
| 　Esc | 關覆蓋層 | 不叫 |
| 全螢幕（PrintScreen） | 抓游標所在螢幕、存檔 + 複製 | `saved` |
| 視窗（Alt+PrintScreen） | 抓前景視窗範圍、存檔 + 複製 | `saved` |
| 系統匣：開啟 DuckShot / 設定 / 結束 | — | `--doorbell show`、`--doorbell settings` |

**我的決定**：分類 toast 交給 DuckShot，所以冷啟動時 toast 會晚 2~3 秒出現；檔案已經存好、也已複製，
所以不影響最常用的流程。之後真的嫌晚再把 toast 也搬進門鈴。

### 擷取

- `Graphics.CopyFromScreen`（GDI BitBlt），Per-Monitor V2 DPI（manifest），以實體像素抓，覆蓋層一個螢幕像素對一個畫布像素。
- GDI 預設不含游標，符合 `hideCursor` 預設；`hideCursor=false` 時用 `GetCursorInfo` + `DrawIcon` 補畫。
- 覆蓋層只在按鍵時建立，關掉就 Dispose 並釋放點陣圖（常駐時不留整張畫面在記憶體）。

### 開機與安裝

- DuckShot 安裝包把 `DuckShotDoorbell.exe` 放在 `resources/doorbell/`。
- DuckShot 啟動時如果門鈴沒在跑就把它帶起來，並寫 HKCU Run 讓它開機啟動（設定裡可關）。**我的決定**。
- 門鈴結束（系統匣「結束」）時一起送 `--doorbell quit` 給 DuckShot。

### 審查後補的決定（都是我的決定）

- **覆蓋層開著時不叫醒 DuckShot**：DuckShot 的分類 toast 會搶 1~9 鍵、而且蓋在最上層。
  所以門鈴把 `saved` 排隊，等覆蓋層關掉才送「最後一張」。連續截圖存了好幾張也只送最後一張（toast 本來就只管最新一張）。
- **門鈴自己掛了**：攔住未處理例外 → 寫 log → 重新啟動自己（一分鐘內連掛 3 次就放棄，避免無限重開）。
  兩邊都沒在跑時快捷鍵會沒反應，直到下次開 DuckShot 或登入；門鈴夠小、夠單純，接受這個缺口。
- **系統匣「結束」= 全部關掉**：門鈴和 DuckShot 都結束。下次手動開 DuckShot 會把門鈴帶回來。
- **總開關**：settings.json 的 `doorbellEnabled === false` 時，DuckShot 完全照舊（自己聽快捷鍵、不帶門鈴、不寫開機啟動）。
  這輪不做設定頁的按鈕，改檔就能關，萬一門鈴出事有退路。
- **開機啟動**：只控制 HKCU Run 那一筆，跟總開關分開。

## 驗收（實測，數字寫進回報）

1. 門鈴 idle private < 30 MB；DuckShot 閒置 10 分鐘後整個關掉，全機少 ~300 MB。
2. 按鍵到覆蓋層可見 < 150 ms（門鈴自己記 log）。
3. 1 / 2 / 4 / Esc 不產生 DuckShot 程序；3 / 5 / 存檔後 toast 會叫醒並完成。
4. 門鈴沒開時 DuckShot 一切照舊（現有 52 個測試 + 手動按一次快捷鍵）。
5. 連續 50 次區域截圖，門鈴記憶體回到 idle ± 10 MB。

## 留給實作者

- kit 的 Electron 端測試用 node:test；C# 部分用 xUnit 測非畫面的邏輯（設定解析、快捷鍵字串轉換、檔名、選區數學）。
- 覆蓋層的外觀照 capture.html（暗幕、選取框、尺寸提示、工具列六顆按鈕），細節自行對齊。
