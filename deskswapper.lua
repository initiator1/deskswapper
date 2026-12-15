local module = {}
local button = hs.menubar.new(true, "DeskSwapper")
local task
local home = os.getenv("HOME")

local function ready()
    button:setTitle("⇄")
    button:setTooltip("DeskSwapper · Switch monitor, keyboard and mouse to the PC")
end

function module.switchToPC()
    if task and task:isRunning() then return end

    button:setTitle("⇄ …")
    task = hs.task.new("/opt/homebrew/bin/python3", function(code, _, stderr)
        task = nil
        ready()
        if code ~= 0 then
            local message = (stderr or ""):gsub("%s+$", ""):match("([^\n]+)$")
            hs.alert.show(message or "The desk switch could not finish.")
        end
    end, { home .. "/.local/bin/deskswapper", "pc" })
    if not task or not task:start() then
        task = nil
        ready()
        hs.alert.show("Could not start the desk switch.")
    end
end

ready()
button:setClickCallback(module.switchToPC)

return module
