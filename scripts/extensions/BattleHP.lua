local function BattleHP()
    local self = {name="Battle HP", author="PokeRNGPilot", version="1.0"}
    local last, history = {}, {}
    function self.afterBattleBegins()
        last, history = {}, {}
    end
    function self.afterBattleDataUpdate()
        for i=1,9 do
            local mon = Party[i]
            local old = last[i]
            if mon and old and mon.pid == old.pid and mon.hp ~= old.hp then
                table.insert(history,1,string.format("%d   Lv.%d   %d → %d   (%+d HP)",i,mon.level,old.hp,mon.hp,mon.hp-old.hp))
                history[13]=nil
            end
            last[i]=mon
        end
        self.status=table.concat(history,"\n")
    end
    return self
end
return BattleHP
