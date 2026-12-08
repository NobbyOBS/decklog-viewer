-- OBS script: starts the local card server with OBS and adds a "remove card" hotkey.
-- Add it under Tools > Scripts. Windows only.
local obs = obslua
local ffi = require("ffi")

ffi.cdef[[
unsigned long GetCurrentProcessId(void);
int MultiByteToWideChar(unsigned int cp, unsigned long flags, const char* str, int len,
                        wchar_t* out, int outlen);
void* ShellExecuteW(void* hwnd, const wchar_t* op, const wchar_t* file,
                    const wchar_t* params, const wchar_t* dir, int show);
]]
local shell32 = ffi.load("shell32")

local PORT = 17817
local HIDE = 0 -- SW_HIDE: no console window
local hotkey = obs.OBS_INVALID_HOTKEY_ID

-- OBS gives paths as UTF-8; Windows needs UTF-16 or accented and Japanese folder names break.
local function wide(text)
    local size = ffi.C.MultiByteToWideChar(65001, 0, text, -1, nil, 0)
    local buffer = ffi.new("wchar_t[?]", size)
    ffi.C.MultiByteToWideChar(65001, 0, text, -1, buffer, size)
    return buffer
end

local function run_hidden(program, args)
    local result = shell32.ShellExecuteW(nil, wide("open"), wide(program), wide(args), nil, HIDE)
    local code = tonumber(ffi.cast("intptr_t", result))
    if code <= 32 then
        obs.script_log(obs.LOG_WARNING, "Could not run " .. program .. " (Windows error " .. code .. ")")
    end
end

local function start_server()
    local folder = script_path():gsub("/", "\\")
    -- Run through cmd so that errors from before the server can log anything (blocked or
    -- broken script) still end up in startup.log.
    run_hidden("cmd.exe", string.format(
        '/s /c "powershell.exe -NoProfile -WindowStyle Hidden -File "%sserver.ps1" ' ..
        '-Port %d -ParentPid %d > "%sstartup.log" 2>&1"',
        folder, PORT, tonumber(ffi.C.GetCurrentProcessId()), folder))
    obs.script_log(obs.LOG_INFO, "Starting card server. If the dock cannot connect, see " ..
        folder .. "startup.log and server.log")
end

local function hide_card(pressed)
    if not pressed then return end
    run_hidden("curl.exe", string.format(
        '-s -m 5 -H "X-Bushi: 1" -d "" http://localhost:%d/api/hide', PORT))
end

function script_description()
    return string.format(
        "<b>Decklog Viewer OBS Plugin</b><br><br>" ..
        "Control panel (Docks &gt; Custom Browser Docks): http://localhost:%d/<br>" ..
        "Overlay (Browser source): http://localhost:%d/overlay<br><br>" ..
        "Set the remove-card hotkey under Settings &gt; Hotkeys.<br>" ..
        "Problems are recorded in startup.log and server.log next to this script.", PORT, PORT)
end

function script_load(settings)
    start_server()
    hotkey = obs.obs_hotkey_register_frontend("bushinavi_hide_card", "Decklog Viewer: remove card from screen", hide_card)
    local saved = obs.obs_data_get_array(settings, "bushinavi_hide_card")
    obs.obs_hotkey_load(hotkey, saved)
    obs.obs_data_array_release(saved)
end

function script_save(settings)
    local saved = obs.obs_hotkey_save(hotkey)
    obs.obs_data_set_array(settings, "bushinavi_hide_card", saved)
    obs.obs_data_array_release(saved)
end
