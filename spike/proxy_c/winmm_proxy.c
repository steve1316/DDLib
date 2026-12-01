// Spike winmm.dll. winmm.def forwards everything else to System32.
// The first timer call loads ddlib_spike.dll, if ddlib_spike.enable is next to the exe.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

typedef UINT(WINAPI *period_fn)(UINT);
typedef DWORD(WINAPI *time_fn)(void);
typedef void (*start_fn)(void);

static period_fn g_begin;
static period_fn g_end;
static time_fn g_time;
static volatile LONG g_started;

// Loads ddlib_spike.dll from the exe folder and calls its start export.
static void start_spike(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetModuleFileNameW(NULL, path, MAX_PATH);
    while (n > 0 && path[n - 1] != L'\\')
        n--;
    lstrcpynW(path + n, L"ddlib_spike.enable", MAX_PATH - n);
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES)
        return;
    lstrcpynW(path + n, L"ddlib_spike.dll", MAX_PATH - n);
    HMODULE lib = LoadLibraryW(path);
    start_fn start = lib ? (start_fn)(void *)GetProcAddress(lib, "ddlib_start") : NULL;
    if (start)
        start();
}

// Runs once: finds the real timer functions, then starts the spike.
static void init(void)
{
    if (g_started || InterlockedCompareExchange(&g_started, 1, 0) != 0)
        return;
    wchar_t path[MAX_PATH];
    UINT n = GetSystemDirectoryW(path, MAX_PATH);
    lstrcpynW(path + n, L"\\winmm.dll", MAX_PATH - n);
    HMODULE real = LoadLibraryW(path);
    g_begin = (period_fn)(void *)GetProcAddress(real, "timeBeginPeriod");
    g_end = (period_fn)(void *)GetProcAddress(real, "timeEndPeriod");
    g_time = (time_fn)(void *)GetProcAddress(real, "timeGetTime");
    start_spike();
}

UINT WINAPI timeBeginPeriod(UINT period)
{
    init();
    return g_begin ? g_begin(period) : 0;
}

UINT WINAPI timeEndPeriod(UINT period)
{
    init();
    return g_end ? g_end(period) : 0;
}

DWORD WINAPI timeGetTime(void)
{
    init();
    return g_time ? g_time() : 0;
}
