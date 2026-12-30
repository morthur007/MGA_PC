// Optional offline profiler. No managed callbacks during collection.
#include <windows.h>
#include <stdio.h>
static LONG count;
static struct {int kind; LARGE_INTEGER tick;} sample[4096];
static void event(void *p, int kind, int gen, int serial) {
    LONG i=InterlockedIncrement(&count)-1;
    if(i<4096){sample[i].kind=kind;QueryPerformanceCounter(&sample[i].tick);}
}
__declspec(dllexport) int install(void *module){
    void *(*create)(void*)=(void*)GetProcAddress(module,"mono_profiler_create");
    void (*hook)(void*,void*)=(void*)GetProcAddress(module,"mono_profiler_set_gc_event_callback");
    if(!create||!hook)return 0;
    hook(create(&count),event);return 1;
}
__declspec(dllexport) void dump(void){
    LARGE_INTEGER freq;QueryPerformanceFrequency(&freq);
    printf("FREQ %lld\n",freq.QuadPart);
    for(int i=0;i<count&&i<4096;i++)printf("GC %d %lld\n",sample[i].kind,sample[i].tick.QuadPart);
    fflush(stdout);
}
