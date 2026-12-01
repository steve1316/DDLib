// DDLib winmm.dll proxy. The game loads it from its own folder.
// Every export jumps to the System32 winmm (see exports.S). DllMain fills the jump table.
// The first timer call loads ddlib.dll next to the exe and calls ddlib_start, unless ddlib.disable is there.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exports_gen.h"

typedef UINT(WINAPI *period_fn)(UINT);
typedef DWORD(WINAPI *time_fn)(void);
typedef void (*start_fn)(void);

// Real function for each stub in exports.S, in `g_names` order.
void *g_real[REAL_COUNT];

static period_fn g_begin;
static period_fn g_end;
static time_fn g_time;
static volatile LONG g_started;

// Stand-in for an export the System32 winmm does not have. Returns 0.
static INT_PTR missing_export(void)
{
    return 0;
}

// Loads ddlib.dll from the exe folder and calls ddlib_start, unless ddlib.disable is there.
static void start_ddlib(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetModuleFileNameW(NULL, path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH)
        return;
    while (n > 0 && path[n - 1] != L'\\')
        n--;
    lstrcpynW(path + n, L"ddlib.disable", MAX_PATH - n);
    if (GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES)
        return;
    lstrcpynW(path + n, L"ddlib.dll", MAX_PATH - n);
    HMODULE lib = LoadLibraryW(path);
    start_fn start = lib ? (start_fn)(void *)GetProcAddress(lib, "ddlib_start") : NULL;
    if (start)
        start();
}

// Starts DDLib once, on the first timer call. That is after DllMain, so loading a DLL is safe.
static void init(void)
{
    if (g_started || InterlockedCompareExchange(&g_started, 1, 0) != 0)
        return;
    start_ddlib();
}

UINT WINAPI timeBeginPeriod(UINT period)
{
    init();
    return g_begin(period);
}

UINT WINAPI timeEndPeriod(UINT period)
{
    init();
    return g_end(period);
}

DWORD WINAPI timeGetTime(void)
{
    init();
    return g_time();
}

// Loads the System32 winmm and fills the jump table. Fails the load if that winmm is missing.
BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason != DLL_PROCESS_ATTACH)
        return TRUE;
    DisableThreadLibraryCalls(inst);

    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH - 11)
        return FALSE;
    lstrcpynW(path + n, L"\\winmm.dll", MAX_PATH - n);
    HMODULE real = LoadLibraryW(path);
    if (!real)
        return FALSE;

    for (int i = 0; i < REAL_COUNT; i++)
    {
        FARPROC p = GetProcAddress(real, g_names[i]);
        g_real[i] = p ? (void *)p : (void *)missing_export;
    }
    g_begin = (period_fn)(void *)GetProcAddress(real, "timeBeginPeriod");
    g_end = (period_fn)(void *)GetProcAddress(real, "timeEndPeriod");
    g_time = (time_fn)(void *)GetProcAddress(real, "timeGetTime");
    return g_begin && g_end && g_time;
}
