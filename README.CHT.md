# CS2MCP — Cities: Skylines II 的 MCP 伺服器

[English](README.md) | [简体中文](README.CHS.md) | 正體中文 | [日本語](README.JPN.md)

CS2MCP 由一個 MCP 伺服器和一個遊戲內模組組成，供 MCP 用戶端與執行中的 Cities: Skylines II 互動。提供的工具包括讀取城市資料、控制相機、擷取畫面、建造道路與建築、劃設分區、管理財政與政策，以及控制模擬時間。

## 架構

```
MCP 用戶端
      │  MCP (stdio)
      ▼
cs2-mcp  (mcp-server/，Node.js 處理程序)
      │  HTTP，僅限本機 127.0.0.1:8642
      ▼
CS2MCP 橋接模組  (CS2MCP.Bridge/，遊戲處理程序內)
      │  ECS 讀寫皆在模擬主執行緒上執行
      ▼
Cities: Skylines II
```

- 遊戲內模組（C#）：在遊戲處理程序內以 `TcpListener` 執行一個只繫結 127.0.0.1 的小型 HTTP 伺服器。請求由監聽執行緒排入佇列，再由註冊於 `SystemUpdatePhase.UIUpdate` 的 ECS System 在模擬主執行緒上執行（暫停時也可使用）。建造操作透過自訂的 `ToolBaseSystem`，使用遊戲原生的定義／驗證／套用流程；拆除則使用推土機流程，不會繞過遊戲驗證直接修改實體。
- MCP 伺服器（TypeScript）：將 MCP 工具呼叫轉換為對橋接模組的 HTTP 請求，使用 stdio 傳輸。

## 系統需求

- Windows + Cities: Skylines II（Steam 版）
- .NET SDK 8.0+（建置模組）
- Node.js 18+（執行 MCP 伺服器）

## 建置與安裝

```powershell
# 1. 建置遊戲內模組（完成後自動部署到遊戲的本機 Mods 資料夾）
dotnet build CS2MCP.Bridge\CS2MCP.Bridge.csproj

# 2. 建置 MCP 伺服器
cd mcp-server
npm install
npm run build
```

模組會部署到 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\CS2MCP\`，並在遊戲啟動時自動載入，不需要發佈到 Paradox Mods。若要暫時停用，請將該資料夾重新命名為 `.CS2MCP`。

### 遊戲路徑設定

建置模組時需要參考遊戲資料夾中的組件。搜尋順序如下（採用最先找到的項目）：

1. 命令列參數：`dotnet build -p:GamePath="X:\...\Cities Skylines II"`
2. 環境變數 `CS2_PATH`
3. 環境變數 `CSII_INSTALLATIONPATH`（由官方模組開發工具鏈設定）
4. 自動偵測常見的 Steam 收藏庫位置（`C:\Program Files (x86)\Steam`，以及常見磁碟機代號下的 `Steam` / `SteamLibrary`）

若找不到遊戲，建置會失敗並顯示錯誤訊息。設定環境變數的範例：

```powershell
setx CS2_PATH "D:\Steam\steamapps\common\Cities Skylines II"
```

### 執行階段環境變數（支援 .env）

MCP 伺服器透過 [dotenv](https://github.com/motdotla/dotenv) 讀取 `mcp-server/.env`（請參考 `.env.example`）：

| 變數 | 適用範圍 | 預設值 | 說明 |
|---|---|---|---|
| `CS2_BRIDGE_URL` | MCP 伺服器 | `http://127.0.0.1:8642` | 橋接模組的位址 |
| `CS2MCP_PORT` | 遊戲處理程序 | `8642` | 橋接模組的監聽連接埠（變更時需同步修改 `CS2_BRIDGE_URL`） |
| `CS2MCP_TOKEN` | 遊戲處理程序與 MCP 伺服器 | *（未設定）* | 選用的共用密鑰，以 `X-CS2MCP-Token` 標頭傳送；在遊戲處理程序設定後，除了 `/ping` 以外的所有路由都必須附上。此外，無論是否設定，帶有 `Origin` 標頭或 `Host` 並非回送位址的請求一律拒絕，會變更狀態的路由則必須使用 POST |
| `CS2_PATH` | 建置階段 | 自動偵測 | 遊戲安裝資料夾 |

## 用戶端設定

伺服器使用 stdio 傳輸，可搭配任何支援 stdio 的 MCP 用戶端。建置完成後，將它加入用戶端的 MCP 設定。許多用戶端使用以下格式：

```json
{
  "mcpServers": {
    "cs2": {
      "command": "node",
      "args": ["<儲存庫路徑>\\mcp-server\\dist\\index.js"]
    }
  }
}
```

如果用戶端使用不同的設定格式，請將啟動命令設為 `node`，並以 `mcp-server\dist\index.js` 的路徑作為參數。

儲存庫根目錄另有一份 [.mcp.json](.mcp.json)，其中已註冊 `cs2` 伺服器，供支援從該檔案讀取專案層級設定的用戶端使用。

啟動遊戲並載入存檔後，可以提出這類請求：「看看我的城市財政狀況」、「在河邊劃設一片住宅區」、「蓋一條路把工業區接上高速公路」。

## 工具總覽（83 個）

### 狀態與畫面

| 工具 | 說明 |
|---|---|
| `cs2_ping` | 橋接模組是否運作、模組版本、遊戲模式（載入存檔時也會回應） |
| `cs2_game_state` | 模式、城市名稱、暫停／速度、遊戲內日期與時間 |
| `cs2_city_overview` | 人口、幸福指數、健康度、資金、XP、日期 |
| `cs2_screenshot` | 目前畫面的 PNG（於影格結束時擷取，預設寬度 1280 像素） |
| `cs2_get_camera` / `cs2_set_camera` | 讀取與設定相機（觀察點／角度／縮放），可搭配 `cs2_screenshot` 取景 |

### 城市資料

| 工具 | 說明 |
|---|---|
| `cs2_demand` | 住商工（RCI）需求與需求因素（內部刻度 0-255，僅在模擬進行時更新） |
| `cs2_budget` | 收支明細：14 項收入／15 項支出來源 |
| `cs2_city_services` | 電力、供水與汙水、垃圾狀態 |
| `cs2_labor` | 就業、失業、各教育程度的職缺、年齡結構 |
| `cs2_statistics` | 60 多種統計項目的時間序列（每個遊戲日 32 個取樣） |
| `cs2_terrain` | 全地圖高度圖與水深網格 |
| `cs2_gridmap` | 遊戲原生的網格圖層：土地價值、土地／空氣／噪音汙染、地下水 |
| `cs2_zoning` | 分區現況彙總（各類分區的已占用／空置數量） |
| `cs2_notifications` | 所有世界內警告圖示（缺電、缺水、廢棄等）及其目標實體 |
| `cs2_traffic` | 全城交通流量、最壅塞的道路（流量百分比、車流量、每日四個時段）與交通瓶頸，採用遊戲本身的數據 |
| `cs2_vehicles` | 依類型與目的地統計行駛中的車輛、停下的車輛在等待什麼、造成堵塞的車列首車，以及互相卡住的迴圈 |
| `cs2_road_graph` | 區域內的路段及其路口、方向、流量與交通號誌燈（可選擇包含所有網路，含車站軌道） |
| `cs2_production` | 各資源的經濟 > 生產分頁資料：產量、消耗（公司原料、家庭、商業／工業／辦公、維護）、盈餘或短缺、進出口、儲存量與容量 |
| `cs2_resources` | 自然資源網格（沃地、礦石、石油、魚取自遊戲的網格圖，森林取自樹木的木材量），附總量與蘊藏最豐富的區塊 |
| `cs2_inspect` | 單一實體的詳細資料（居民／員工／狀態旗標） |

### 建造

| 工具 | 說明 |
|---|---|
| `cs2_find_prefabs` | 依名稱搜尋建築／道路／網路／樹木預製件 |
| `cs2_place_building` | 放置建築／樹木（自動取樣地形高度、可旋轉、原生驗證） |
| `cs2_build_road` | 任意網路路段：直線／以 `cx,cz` 指定曲線／以 `e1,e2` 指定高度（橋梁、匝道） |
| `cs2_upgrade_road` | 道路升級：草坪／樹木／寬闊人行道／音障／停車／路燈／中央分隔島 |
| `cs2_set_junction_control` | 將路口設為交通號誌燈、無號誌、全向停車或遊戲預設值（即路口工具的節點升級） |
| `cs2_replace_road` | 就地變更現有路段的道路類型（道路工具的替換模式）：拓寬高速公路、將街道改為單行道 |
| `cs2_replace_net` | 就地將路段或軌道升級為同系列的其他預製件（例如將 Twoway Train Track 換成 Double Train Track，地鐵軌道亦可）；逐段驗證，支援 dryRun，最多 30 段 |
| `cs2_connect_road` | 建造道路或軌道，兩端會貼齊現有路口或分割現有路段（與道路工具的貼齊相同），可選擇抬高或降低 |
| `cs2_build_grid` / `cs2_grid_status` / `cs2_cancel_grid` | 以單一背景工作建造整片街道網格（主要／中型／次要道路、排除圈、略過現有道路、跨水架橋，並可選擇劃設分區且保留已占用的格子）；可查詢進度或取消。`dryRun` 可預覽規劃 |
| `cs2_tool_status` | 目前使用中的建造工具、待處理階段與看門狗復原次數 |
| `cs2_prefab_info` | 建築的占地、尺寸、放置規則與造價，或網路的寬度與圖層 |
| `cs2_place_shoreline` | 在水岸放置港口、抽水站等臨水建築，貼齊方式與遊戲的放置工具相同 |
| `cs2_place_roadside` | 將車站、機廠或服務建築緊貼路段放置並面向道路 |
| `cs2_specialized_area` | 列出特化工業預留建築與現有開採區；或將農業／林業／礦石／石油／漁業預留建築沿道路放置（連同遊戲選定的開採建築及其開採區）；也可像遊戲的區域工具一樣，以多邊形繪製或重繪開採區（形狀、重疊以及與建築的距離由遊戲檢查） |
| `cs2_buildings_near` | 某地點周圍的建築及其種類、占地與朝向，用於尋找空地或確認要清除的對象 |
| `cs2_zone_area` / `cs2_list_zones` | 劃設矩形分區（`None` 為清除）與列出分區類型 |
| `cs2_demolish` | 拆除建築／路段／樹木／行政區（推土機流程） |
| `cs2_list_buildings` / `cs2_list_roads` / `cs2_list_objects` | 實體清單（ID、座標） |

`cs2_zone_area` 可傳入完整的矩形座標（`x1`、`z1`、`x2`、`z2`），或中心點（`x`、`z`）與 `radius`（正方形的半邊長，預設 32 公尺）。中心點模式選取的是正方形，不是圓形。預設會覆蓋現有分區；使用 `overwrite=false` 則只填入未劃設分區的格子。`zone="None"` 一律清除現有分區。

網格劃設分區使用遊戲的暫存區塊與套用流程，並保留已占用與被排除的格子。狀態中的 `cellsSubmitted` 是提交的格子修改數，不代表已確認長出建築。載入不同的城市後，原本的網格工作會失敗。結果不明的道路操作不會自動重試，請先檢查現場再重試。`cs2_connect_road dryRun=true` 只預覽貼齊結果，不會實際建造。

迴歸檢查：執行 `cd mcp-server && npm test`；在儲存庫根目錄執行 `pwsh -File tests/bridge-regressions.ps1` 可檢查網格規劃，不需要啟動遊戲。

### 財政與政策

| 工具 | 說明 |
|---|---|
| `cs2_get_taxes` / `cs2_set_tax` | 四大分區類別的稅率（限制在遊戲允許的範圍內） |
| `cs2_resource_tax` | 讀取或設定單一產出資源（例如礦物）的工業稅率，或列出全部 |
| `cs2_policies` / `cs2_set_policy` | 城市政策（含在地化名稱） |
| `cs2_service_budgets` / `cs2_set_service_budget` | 各項服務的預算滑桿，50-150% |
| `cs2_get_fees` / `cs2_set_fee` | 服務費（電力／供水／醫療／教育等） |
| `cs2_get_loan` / `cs2_set_loan` | 借款／償還貸款 |
| `cs2_list_districts` / `cs2_create_district` | 列出行政區／以多邊形繪製行政區 |
| `cs2_district_detail` / `cs2_reshape_district` | 行政區的多邊形節點、面積、名稱與政策／透過遊戲的區域工具重繪多邊形（會驗證） |
| `cs2_rename_district` / `cs2_delete_district` | 重新命名行政區／透過推土機流程刪除 |
| `cs2_district_policies` / `cs2_set_district_policy` | 行政區政策 |
| `cs2_tiles_info` | 已擁有的地圖區塊／維護費資訊 |
| `cs2_list_map_tiles` / `cs2_buy_map_tiles` | 列出地圖區塊（所有權、自然特徵、剩餘許可數）／透過遊戲本身的購買邏輯購買區塊（價格、許可與資金由遊戲檢查） |

### 大眾運輸

| 工具 | 說明 |
|---|---|
| `cs2_list_transit_stops` | 站點的類型、名稱、位置、所屬車站、所依附的道路與停靠路線；`airplane` 會列出機場登機門（客運或貨運）與地圖的航空外部連接點 |
| `cs2_place_transit_stop` | 透過物件工具流程放置路邊公車站／電車站（由遊戲依附、貼齊並驗證） |
| `cs2_create_transit_line` | 透過路線工具流程，依序經過各站點建立路線（站點 ID、車站建築，或會貼齊站點的座標）；會等待遊戲完成尋路，並拒絕無法到達的區段 |
| `cs2_create_route` | 建立客運航線，或飛機、火車、船舶的貨運路線，行經機場登機門或貨機停機位、貨運站、港口與外部連接點，與遊戲的航線及貨運路線工具相同 |
| `cs2_list_transit_lines` | 路線及運輸面板上的數據（站點數、車輛數、車上乘客、使用率、長度、排班），可選擇列出各站候車人數 |
| `cs2_delete_transit_line` | 以與遊戲內建刪除按鈕相同的方式刪除路線 |
| `cs2_line_policies` / `cs2_set_line_policy` | 路線的政策（票價、車輛數等），設定方式與路線面板相同 |
| `cs2_line_vehicles` / `cs2_set_line_vehicles` | 路線可用的車型與載客量，並可指定新車輛使用的車型，與路線面板的車輛選擇相同 |

### 時間與其他操作

| 工具 | 說明 |
|---|---|
| `cs2_set_simulation` | 暫停／設定速度（0-8） |
| `cs2_run_simulation` | 定時執行：模擬 N 個遊戲小時後自動暫停（預設會關閉造成阻擋的里程碑彈出視窗） |
| `cs2_wait_simulation` | 等待模擬再次暫停（例如定時執行結束），單次最長等待現實時間 55 秒（預設 50 秒），之後回傳遊戲狀態與城市概況；若有阻擋式彈出視窗則提前返回 |
| `cs2_popups` | 阻擋式彈出視窗的狀態：待處理的里程碑／標誌性建築對話框、強制暫停的原因 |
| `cs2_dismiss_popups` | 關閉已開啟的里程碑／標誌性建築彈出視窗（解除強制暫停） |
| `cs2_set_popups` | 關閉遊戲的阻擋式彈出視窗，或讓模組自動關閉它們 |
| `cs2_save_game` | 觸發存檔（建議在大量變更前使用） |

## 疑難排解

- `cs2_ping` 無法連線：模組未載入。請檢查 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Logs\CS2MCP.log`（正常應包含 `bridge listening on ...`）；若沒有這個檔案，請檢查 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Player.log`。
- 409 no city loaded：仍在主選單，請先載入存檔。
- 模擬一直暫停／`cs2_run_simulation` 沒有反應：有里程碑或標誌性建築的彈出視窗開啟中，期間遊戲會在每個影格強制將速度設為 0。`cs2_game_state` 會回報 `forcedPause: "popup"`；請使用 `cs2_dismiss_popups` 關閉，或以 `cs2_set_popups blocking=false` 停用這類視窗。
- 解鎖狀態看起來不正確：載入存檔後先短暫取消暫停一次（在模擬執行之前，與解鎖相關的端點會回傳 `stalenessWarning`）。
- 連接埠衝突：為遊戲處理程序設定 `CS2MCP_PORT`，並同步修改 `.env` 中的 `CS2_BRIDGE_URL`。

## 已知限制／開發藍圖

- 尚未實作地形改造
- 大眾運輸：可放置路邊公車站與電車站；火車站與地鐵站屬於車站建築（以 `cs2_place_building` 放置），必須以軌道相連。只有在存在同類型機廠且模擬執行中時，路線才會有車輛
- 匝道只能連接在路段端點（節點），尚不支援在路段中間平順匯入
- 螢幕擷取畫面為遊戲目前的算繪結果：開啟道路工具面板時，遊戲會以白色輪廓模式顯示道路

## 免責聲明與致謝

- 本專案為非官方社群模組，與 Colossal Order 及 Paradox Interactive 無關。
- `CS2MCP.Bridge/CreateDefinitions.cs` 移植自 [LineTool-CS2](https://github.com/algernon-A/LineTool-CS2)（Apache-2.0，© algernon），其中包含源自遊戲反編譯程式碼的部分，適用 Paradox Interactive 使用者協議。
- 感謝 CS2 模組社群。本專案參考了 LineTool、InfoLoom、Traffic、unity-mcp 等專案的公開程式碼。

## 授權條款

[Apache-2.0](LICENSE)
