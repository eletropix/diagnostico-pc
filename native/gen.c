#include "pixcore.c"
#include <stdio.h>
#include <stdlib.h>
#include <time.h>
static double T(){struct timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec+t.tv_nsec*1e-9;}
int main(int c,char**v){void*b=aligned_alloc(64,1<<20);double t=T();
 u64 a=px_cpu(0,1,ITF,b);double t1=T();u64 s=px_cpu(0,0,ITF,b);double t2=T();u64 i=px_cpu(1,0,ITI,b);double t3=T();u64 k=px_cpu(2,0,ITC,b);double t4=T();
 fprintf(stderr,"ms avx %.0f sse %.0f int %.0f cache %.0f\n",(t1-t)*1e3,(t2-t1)*1e3,(t3-t2)*1e3,(t4-t3)*1e3);
 if(c>1){int ok=a==px_ref(0,1)&&s==px_ref(0,0)&&i==px_ref(1,0)&&k==px_ref(2,0);printf("refs %s\n",ok?"OK":"MAL");
  u64 n=1<<20;u64*m=aligned_alloc(64,n*8);Rec r[8];int fail=0;
  for(int ty=0;ty<5;ty++)for(int d=0;d<2;d++){px_fill(m,n,ty,0x1234567,77,0);if(px_check(m,n,ty,0x1234567,77,0,1,d,r,8))fail=1;if(px_check(m,n,ty,0x1234567,77,~0ull,0,d,r,8))fail=1;
   m[5000]^=4;if(px_check(m,n,ty,0x1234567,77,~0ull,0,d,r,8)!=1||r[0].idx!=5077||(r[0].exp^r[0].got)!=4)fail=1;}
  printf("ram %s\n",fail?"MAL":"OK");return !ok||fail;}
 printf("#define ITF 800\n#define ITI 600\n#define ITC 240\n#define REF_AVX 0x%llxull\n#define REF_SSE 0x%llxull\n#define REF_INT 0x%llxull\n#define REF_CACHE 0x%llxull\n",(long long)a,(long long)s,(long long)i,(long long)k);}
