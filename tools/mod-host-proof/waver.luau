-- The Waver of godot/game/enemies/waver/Waver.cs, line for line.
local Waver = {}

local HALF = 128

local function steady(self)
    return if self:facing() < 0 then "steady_left" else "steady_right"
end

function Waver.on_enter_room(self)
    self.angle = 0
    self:play(steady(self))
end

function Waver.behave(self)
    if self:move_across(self:facing() * self:value("speed")) then
        self:turn_round()
        self:play(steady(self))
    else
        local met = self:move_down(self:wave(self.angle + HALF))
        self.angle = (if met then self.angle + HALF else self.angle + self:value("wave_step")) % 256
    end
    if self.angle % HALF == 64 then
        self:play(if self:facing() < 0 then "spin_left" else "spin_right")
    end
end

return Waver
