-- One Button Dribble launcher for PES 2017 Sider 3.
local m = { version = "5.3.0" }

local function log_message(s)
    if type(log) == "function" then log("one_button_dribble: " .. s) end
end

local function norm_dir(p)
    if not p or p == "" then return ".\\" end
    local last = string.sub(p, -1)
    if last ~= "\\" and last ~= "/" then return p .. "\\" end
    return p
end

function m.init(ctx)
    local f = ffi
    if not f and type(require) == "function" then f = require("ffi") end
    if not f then
        log_message("LuaJIT FFI is unavailable; enable luajit.ext.enabled = 1")
        return
    end

    f.cdef[[
        typedef unsigned long obd_DWORD;
        typedef unsigned short obd_WORD;
        typedef void *obd_HANDLE;
        typedef struct {
            obd_DWORD cb; char *lpReserved; char *lpDesktop; char *lpTitle;
            obd_DWORD dwX; obd_DWORD dwY; obd_DWORD dwXSize; obd_DWORD dwYSize;
            obd_DWORD dwXCountChars; obd_DWORD dwYCountChars;
            obd_DWORD dwFillAttribute; obd_DWORD dwFlags; obd_WORD wShowWindow;
            obd_WORD cbReserved2; unsigned char *lpReserved2;
            obd_HANDLE hStdInput; obd_HANDLE hStdOutput; obd_HANDLE hStdError;
        } obd_STARTUPINFOA;
        typedef struct {
            obd_HANDLE hProcess; obd_HANDLE hThread;
            obd_DWORD dwProcessId; obd_DWORD dwThreadId;
        } obd_PROCESS_INFORMATION;
        int __stdcall CreateProcessA(const char *application, char *command_line,
            void *process_attributes, void *thread_attributes, int inherit_handles,
            obd_DWORD creation_flags, void *environment, const char *current_directory,
            obd_STARTUPINFOA *startup_info, obd_PROCESS_INFORMATION *process_info);
        int __stdcall CloseHandle(obd_HANDLE handle);
        obd_DWORD __stdcall GetLastError(void);
        obd_DWORD __stdcall GetCurrentProcessId(void);
    ]]

    local kernel = f.load("kernel32")
    local root = norm_dir(ctx and ctx.sider_dir or ".\\")
    local helper = root .. "modules\\one_button_dribble\\one_button_dribble.exe"
    local config = root .. "modules\\one_button_dribble\\one_button_dribble.ini"
    local pid = tonumber(kernel.GetCurrentProcessId())
    local command = string.format('"%s" "%s" %d', helper, config, pid)
    local command_buffer = f.new("char[?]", #command + 1, command)
    local si = f.new("obd_STARTUPINFOA[1]")
    local pi = f.new("obd_PROCESS_INFORMATION[1]")
    si[0].cb = f.sizeof("obd_STARTUPINFOA")
    si[0].dwFlags = 1
    si[0].wShowWindow = 0

    local ok = kernel.CreateProcessA(helper, command_buffer, nil, nil, 0,
        0x08000000, nil, root, si, pi)
    if ok == 0 then
        log_message("CreateProcessA failed (error=" .. tostring(tonumber(kernel.GetLastError())) .. ")")
        return
    end

    kernel.CloseHandle(pi[0].hThread)
    kernel.CloseHandle(pi[0].hProcess)
    log_message("helper started v5.3.0; native-AI gated SPACE; F10 toggle, F9 stop")
end

return m

[executed on device: Samsung-GlaxyS24 (f04fb1f8-45d6-4f89-a316-3235010b3994)]