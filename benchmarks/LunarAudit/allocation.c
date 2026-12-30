/* Optional offline measurement only. No native calls in the search builds. */
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <string.h>
static DWORD key;
static uint32_t (*size_of)(void*);
static void *(*klass)(void*);
static const char *(*name_of)(void*);
struct Row { void *k; LONG64 bytes, count; char name[96]; };
static struct Row rows[24][512];
static void alloc(void *prof,void *obj) {
    int i=(int)(intptr_t)TlsGetValue(key);
    if(!i||!obj)return;
    TlsSetValue(key,NULL);
    void *k=klass(obj);
    uint32_t size=size_of(obj);
    for(int j=0;j<512;j++){
        struct Row *r=rows[i]+j;
        if(!r->k && !InterlockedCompareExchangePointer(&r->k,k,NULL)){
            snprintf(r->name,sizeof r->name,"%s",name_of(k));
        }
        if(r->k==k){
            InterlockedExchangeAdd64(&r->bytes,(LONG64)size);
            InterlockedIncrement64(&r->count);
            break;
        }
    }
    TlsSetValue(key,(void*)(intptr_t)i);
}
__declspec(dllexport) void scope(int i){TlsSetValue(key,(void*)(intptr_t)i);}
__declspec(dllexport) int install(void *h){
    void *(*create)(void*)=(void*)GetProcAddress(h,"mono_profiler_create");
    void (*hook)(void*,void*)=(void*)GetProcAddress(h,"mono_profiler_set_gc_allocation_callback");
    int (*enable)(void)=(void*)GetProcAddress(h,"mono_profiler_enable_allocations");
    size_of=(void*)GetProcAddress(h,"mono_object_get_size");
    klass=(void*)GetProcAddress(h,"mono_object_get_class");
    name_of=(void*)GetProcAddress(h,"mono_class_get_name");
    if(!create||!hook||!enable||!size_of||!klass||!name_of)return 0;
    key=TlsAlloc();
    if(!enable())return 0;
    hook(create(rows),alloc);
    return 1;
}
__declspec(dllexport) void dump(void){
    for(int i=1;i<24;i++)for(int j=0;j<512;j++){
        struct Row *r=rows[i]+j;
        if(r->count)printf("ALLOC %d %s %lld %lld\n",i,r->name,r->count,r->bytes);
    }
    fflush(stdout);
}
