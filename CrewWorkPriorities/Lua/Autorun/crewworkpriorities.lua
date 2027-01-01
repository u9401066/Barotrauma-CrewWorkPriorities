-- Crew Work Priorities: console commands and client <-> server bridge.
-- The AI logic lives in CSharp/Shared/*.cs (runs on the server / single player).

local NET_REPLY = "cwp.reply"

local COMMANDS = {
    { name = "reload", help = "重新載入 priorities.xml" },
    { name = "status", help = "顯示每個 bot 的工作排程、攜帶物品與人手缺口" },
    { name = "catalog", help = "輸出所有指令/職業/profile/衝突檢查到 catalog.txt" },
    { name = "weapons", args = true, help = "武器分級（2.25.0）：每把武器平時帶著（隨身）、留在軍械庫（重火力）、沒交代不拿（特殊）還是近戰，和原因；可加關鍵字過濾，例如 cwp_weapons Halo" },
    { name = "trace", help = "切換工作追蹤（bot 每次換工作記一行；結束遊戲後存到 ConsoleLogs）" },
    { name = "storage", args = true, help = "列出每個櫃子屬於哪一區、每類東西的主櫃、裡面放了什麼；cwp_storage home 列出主櫃，cwp_storage home <種類> <櫃子編號> 指定主櫃（auto 改回自動）" },
    { name = "ready", help = "出港前整備清單：燃料、砲彈、潛水裝、醫療品、缺貨、待修（現在的狀況）" },
    { name = "perf", help = "效能：CWP 各功能每秒花伺服器多少毫秒、單次最長多久" },
    { name = "compat", help = "相容性報告：哪些模組（含 Lua 模組）也改了 CWP 用到的原版方法，以及這次修正了哪些其他模組的定義錯誤" },
    { name = "mods", help = "你的模組（2.27.0）：每個啟用的模組 CWP 怎麼照顧（專門資料、照功能認、船和地點、沒有影響）、認出什麼、知道會出的問題；也寫到 reports/mods.txt" },
    { name = "medical", help = "醫療知識：每種病症知道哪些治療方法、資料從哪來、哪些還不知道怎麼治（寫到 medical.txt）" },
    { name = "medreport", help = "醫療回報：現在每個船員的傷病、醫官打算怎麼處置或缺什麼藥（也會在無線電上報一次）" },
    { name = "carry", args = true, help = "攜帶帳本：每個 bot 身上每件東西是誰要的（擁有者、原因、拿了多久），沒人要的會被收回；可加名字只看那個人，例如 cwp_carry Brady" },
    { name = "board", args = true, help = "工作板：待辦、租約、人手不足；cwp_board who（每個人在做什麼、性格）、team（外勤整備）、battle [start|stop]（戰鬥整備，60 秒）、assault [ship|station|prepare ship|prepare station|stop]（安全官出擊簡報）、emergency（急救分工）、why <名字>、log、on|off|shadow [種類]（off、shadow＝那一種交給原版）、legacy（2.22.9 已退役，只說明原因）、check（2.21 自檢，只讀）、minds <0..1>、trait <名字> <特質>、record on|off（2.22.2：每次求解寫一行給重播工具）" },
    { name = "meditems", args = true, help = "醫療物品：每個模組的每種醫療物品 CWP 怎麼用（medical.xml、Neurotrauma、宣告、自動判讀、不用和原因）；可加關鍵字過濾，例如 cwp_meditems Enhanced" },
    { name = "home", args = true, help = "母港（2.22.1）：停靠時誰在值班、待辦、玩家的要求、庫存目標和哨站備品；cwp_home bring <物品> [數量] 叫人把東西送給你的角色（單人遊戲也能用；在伺服器主控台打就送給房主）" },
    -- 2.22.2
    { name = "log", args = true, help = "主控台紀錄（2.22.2）：cwp_log <區域|all> key|detail|off 打開或關閉某一區的細節；紀錄檔都寫在 ModConfigs/CrewWorkPriorities/logs；cwp_log f3 讓這台電腦的 F3 顯示每一行，cwp_log f3 key 收起重複和雜訊（2.27.0）" },
    { name = "config", args = true, help = "使用者設定（2.22.2）：cwp_config 看兩個檔的位置和覆蓋幾項；get/set/reset <段>.<屬性> [值]、schema、import <改過的 priorities.xml>、preset vanilla|balanced|autonomy|prev（2.22.3）" },
    { name = "items", args = true, help = "物品（2.22.2）：cwp_items removed [n] 列出 CWP 拆掉或合併掉的東西；cwp_items unknown 列出存檔裡模組沒載入的物品" },
    -- 2.23.1
    { name = "route", args = true, help = "船內路線（2.23.1）：cwp_route list 列出容易卡的路段；站在那裡打 block 封掉、link 接起身邊兩個路點、unblock [編號] 清掉；clear 清空。只改路線記憶，不改船的檔案" },
    { name = "med", args = true, help = "醫藥庫存（2.22.2）：船上每種藥有多少、在哪裡、為什麼不能用" },
}

-- The words typed after a command (a table from LuaCs; anything else gives no words).
local function joinArgs(args)
    local parts = {}
    pcall(function()
        for _, a in ipairs(args) do parts[#parts + 1] = tostring(a) end
    end)
    return table.concat(parts, " ")
end

-- client: the player who sent the command (nil: typed here).
local function callCs(name, arg, client)
    local ok, result
    if client ~= nil then
        ok, result = pcall(Hook.Call, name, arg or "", client)
    elseif arg == nil then
        ok, result = pcall(Hook.Call, name)
    else
        ok, result = pcall(Hook.Call, name, arg)
    end
    if not ok then
        return "[CWP] 呼叫 C# 失敗: " .. tostring(result)
    end
    if result == nil then
        return "[CWP] C# 沒有回應（請確認 LuaCs 已啟用 C# 腳本）"
    end
    return tostring(result)
end

if SERVER then
    local function canManage(client)
        if client == nil then return false end
        if Game.Server ~= nil and client.Connection == Game.Server.OwnerConnection then return true end
        return client.HasPermission(ClientPermissions.All)
    end

    local function reply(client, text)
        local message = Networking.Start(NET_REPLY)
        message.WriteString(text)
        Networking.Send(message, client.Connection)
    end

    for _, cmd in ipairs(COMMANDS) do
        local hook = "cwp." .. cmd.name
        Networking.Receive(hook, function(message, client)
            if not canManage(client) then
                reply(client, "[CWP] 你沒有權限使用 cwp_" .. cmd.name)
                return
            end
            local arg = nil
            if cmd.args then
                local ok, text = pcall(function() return message.ReadString() end)
                if ok then arg = text end
            end
            reply(client, callCs(hook, arg, client))
        end)
        Game.AddCommand("cwp_" .. cmd.name, "Crew Work Priorities: " .. cmd.help, function(args)
            print(callCs(hook, cmd.args and joinArgs(args) or nil))
        end)
    end
end

if CLIENT then
    if Game.IsMultiplayer then
        Networking.Receive(NET_REPLY, function(message)
            print(message.ReadString())
        end)
    end

    for _, cmd in ipairs(COMMANDS) do
        local hook = "cwp." .. cmd.name
        Game.AddCommand("cwp_" .. cmd.name, "Crew Work Priorities: " .. cmd.help, function(args)
            local arg = cmd.args and joinArgs(args) or nil
            -- 2.27.0: this player's own F3 (C# QuietConsole), never the server's business.
            if cmd.name == "log" and arg ~= nil and string.sub(string.lower(arg), 1, 2) == "f3" then
                print(callCs(hook, arg))
                return
            end
            if Game.IsMultiplayer then
                local message = Networking.Start(hook)
                if cmd.args then message.WriteString(arg) end
                Networking.Send(message)
            else
                print(callCs(hook, arg))
            end
        end)
    end

    -- 2.22.1 P2 (玩家要求, <HomeFixes fabhelp>): tells the server which recipe this player has picked at an open fabricator
    -- ("fabricator id|recipe hash|product identifier", "" for none), checked twice a second and sent only when it changes.
    -- The server re-checks it (the player really has that fabricator open, the recipe is the product's and made there) and
    -- fetches what the recipe lacks after <HomeFixes fabdwell> seconds. Optional: without it "!缺 <產品>" still works.
    if Game.IsMultiplayer then
        local FABSEL = "cwp.fabsel"
        local fabselSent = ""
        local fabselFrames = 0

        local function selectedRecipe()
            local me = Character.Controlled
            if me == nil then return "" end
            for i = 1, 2 do
                local item = (i == 1) and me.SelectedItem or me.SelectedSecondaryItem
                if item ~= nil then
                    local fab = item.GetComponentString("Fabricator")
                    if fab ~= nil and fab.SelectedItem ~= nil then
                        local recipe = fab.SelectedItem
                        return tostring(item.ID) .. "|" .. tostring(recipe.RecipeHash) .. "|" .. tostring(recipe.TargetItem.Identifier.Value)
                    end
                end
            end
            return ""
        end

        Hook.Add("think", "cwp.fabsel", function()
            fabselFrames = fabselFrames + 1
            if fabselFrames < 30 then return end
            fabselFrames = 0
            local ok, text = pcall(selectedRecipe)
            if not ok or text == nil then text = "" end
            if text == fabselSent then return end
            fabselSent = text
            pcall(function()
                local message = Networking.Start(FABSEL)
                message.WriteString(text)
                Networking.Send(message)
            end)
        end)
    end
end

-- 2.22.0: the sentinel. LuaCs runs this file even when CWP's C# part didn't load: a compile error after a game update
-- (2.21.2.1: one removed parameter and the whole mod was gone) or C# scripting turned off. Then every cwp_ command only
-- answers "C# 沒有回應" and the bots are vanilla without a word. At each round start, where the C# part would run (the
-- server, or single player; not a multiplayer client), ask its cheapest hook (cwp.alive, the binding line). No answer
-- means it isn't loaded: one red console line (LuaCs's Logger; plain print if that fails) and, on a server, a chat line to
-- the host. When C# answers, nothing at all happens.
do
    local SENTINEL = "[CWP] C# 沒有載入（多半是遊戲更新後編譯失敗）：bot 現在是原版行為"

    local function csAlive()
        local ok, result = pcall(Hook.Call, "cwp.alive")
        return ok and result ~= nil
    end

    local function tellHost()
        if not SERVER or Game.Server == nil then return end
        for _, client in pairs(Client.ClientList) do
            if client.Connection == Game.Server.OwnerConnection then
                Game.SendDirectChatMessage("CWP", SENTINEL, nil, ChatMessageType.Server, client)
            end
        end
    end

    Hook.Add("roundStart", "cwp.sentinel", function()
        if CLIENT and Game.IsMultiplayer then return end
        if csAlive() then return end
        if not pcall(function() Logger.LogError(SENTINEL) end) then print(SENTINEL) end
        pcall(tellHost)
    end)
end
