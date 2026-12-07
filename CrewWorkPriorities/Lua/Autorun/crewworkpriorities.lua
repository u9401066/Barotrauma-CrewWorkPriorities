-- Crew Work Priorities: console commands and client <-> server bridge.
-- The AI logic lives in CSharp/Shared/*.cs (runs on the server / single player).

local NET_REPLY = "cwp.reply"

local COMMANDS = {
    { name = "reload", help = "重新載入 priorities.xml" },
    { name = "status", help = "顯示每個 bot 的工作排程、攜帶物品與人手缺口" },
    { name = "catalog", help = "輸出所有指令/職業/profile/衝突檢查到 catalog.txt" },
    { name = "trace", help = "切換工作追蹤（bot 每次換工作記一行；結束遊戲後存到 ConsoleLogs）" },
    { name = "storage", help = "列出每個櫃子屬於哪一區、為什麼、裡面放了什麼（分區收納）" },
    { name = "ready", help = "出港前整備清單：燃料、砲彈、潛水裝、醫療品、缺貨、待修（現在的狀況）" },
    { name = "perf", help = "效能：CWP 各功能每秒花伺服器多少毫秒、單次最長多久" },
    { name = "compat", help = "相容性報告：哪些模組（含 Lua 模組）也改了 CWP 用到的原版方法" },
    { name = "medical", help = "醫療知識：每種病症知道哪些治療方法、資料從哪來、哪些還不知道怎麼治（寫到 medical.txt）" },
    { name = "medreport", help = "醫療回報：現在每個船員的傷病、醫官打算怎麼處置或缺什麼藥（也會在無線電上報一次）" },
}

local function callCs(name)
    local ok, result = pcall(Hook.Call, name)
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
        Networking.Receive(hook, function(_, client)
            if not canManage(client) then
                reply(client, "[CWP] 你沒有權限使用 cwp_" .. cmd.name)
                return
            end
            reply(client, callCs(hook))
        end)
        Game.AddCommand("cwp_" .. cmd.name, "Crew Work Priorities: " .. cmd.help, function()
            print(callCs(hook))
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
        Game.AddCommand("cwp_" .. cmd.name, "Crew Work Priorities: " .. cmd.help, function()
            if Game.IsMultiplayer then
                Networking.Send(Networking.Start(hook))
            else
                print(callCs(hook))
            end
        end)
    end
end
