local function BattleHP()
    local self = {name="Battle HP", author="PokeRNGPilot", version="1.2", nameZh="双方 HP 变化",
        description="Slots 1–6 are allies, 7–9 are foes. Options cycles through both sides, allies and foes.",
        descriptionZh="1–6 为我方，7–9 为对手。点击选项切换双方、仅我方或仅对手，保留最近 12 条记录。"}
    local last, history = {}, {}
    local mode = TrackerAPI.getExtensionSetting("BattleHP","side")
    if mode~=1 and mode~=2 then mode=0 end
    local function render()
        local lines = {({"1–9","1–6","7–9"})[mode+1]}
        for _,entry in ipairs(history) do
            if mode == 0 or (mode == 1) == (entry.slot <= 6) then
                lines[#lines+1] = entry.text
            end
        end
        self.status=table.concat(lines,"\n")
    end
    function self.configureOptions()
        mode=(mode+1)%3
        TrackerAPI.saveExtensionSetting("BattleHP","side",mode)
        render()
    end
    function self.afterBattleBegins()
        last, history = {}, {}
    end
    function self.afterBattleDataUpdate()
        for i=1,9 do
            local mon = Party[i]
            local old = last[i]
            if mon and old and mon.pid == old.pid and mon.hp ~= old.hp then
                table.insert(history,1,{slot=i,text=string.format("%d   Lv.%d   %d → %d   (%+d HP)",i,mon.level,old.hp,mon.hp,mon.hp-old.hp)})
                history[13]=nil
            end
            last[i]=mon
        end
        render()
    end
    render()
    return self
end
return BattleHP
