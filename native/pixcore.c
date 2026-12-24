/* pixcore - motor de stress/verificacao de CPU e RAM do EletroPix HardTest */
#include <stdint.h>
#include <string.h>
#include <immintrin.h>
#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API
#endif
#include "refs.h"
typedef uint64_t u64;
static inline u64 rotl(u64 x,int r){return (x<<r)|(x>>(64-r));}
static inline u64 mix(u64 h,u64 v){h^=v;h*=0x9E3779B97F4A7C15ull;return rotl(h,29);}
API int px_isa(void){__builtin_cpu_init();return (__builtin_cpu_supports("avx2")&&__builtin_cpu_supports("fma"))?1:0;}

/* Mapa logistico caotico: um unico bit errado propaga-se ate ao fim */
__attribute__((target("avx2,fma"))) static u64 fp_avx(u64 it){
  u64 h=1469598103934665603ull;
  for(u64 b=0;b<it;b++){
    __m256d r=_mm256_set1_pd(3.9876);
#define I(n) __m256d x##n=_mm256_set_pd(.11+n*.013+(b&15)*.01,.23+n*.017,.37+n*.019,.41+n*.023);
    I(0)I(1)I(2)I(3)I(4)I(5)I(6)I(7)I(8)I(9)I(10)I(11)
#undef I
    for(int i=0;i<20000;i++){
#define S(n) x##n=_mm256_mul_pd(r,_mm256_fnmadd_pd(x##n,x##n,x##n));
      S(0)S(1)S(2)S(3)S(4)S(5)S(6)S(7)S(8)S(9)S(10)S(11)
#undef S
    }
    u64 t[4];
#define O(n) _mm256_storeu_pd((double*)t,x##n);h=mix(h,t[0]);h=mix(h,t[1]);h=mix(h,t[2]);h=mix(h,t[3]);
    O(0)O(1)O(2)O(3)O(4)O(5)O(6)O(7)O(8)O(9)O(10)O(11)
#undef O
  }
  _mm256_zeroupper();return h;}
static u64 fp_sse(u64 it){
  u64 h=1469598103934665603ull;
  for(u64 b=0;b<it;b++){
    __m128d r=_mm_set1_pd(3.9876);
#define I(n) __m128d x##n=_mm_set_pd(.11+n*.013+(b&15)*.01,.23+n*.017);
    I(0)I(1)I(2)I(3)I(4)I(5)I(6)I(7)I(8)I(9)
#undef I
    for(int i=0;i<20000;i++){
#define S(n) x##n=_mm_mul_pd(r,_mm_sub_pd(x##n,_mm_mul_pd(x##n,x##n)));
      S(0)S(1)S(2)S(3)S(4)S(5)S(6)S(7)S(8)S(9)
#undef S
    }
    u64 t[2];
#define O(n) _mm_storeu_pd((double*)t,x##n);h=mix(h,t[0]);h=mix(h,t[1]);
    O(0)O(1)O(2)O(3)O(4)O(5)O(6)O(7)O(8)O(9)
#undef O
  }
  return h;}
static u64 intk(u64 it){
  u64 a=1,b=2,c=3,d=5,e=7,f=11,h=13;
  for(u64 k=0;k<it*30000;k++){
    a=rotl(a*0xBF58476D1CE4E5B9ull+k,31);b^=a+(b<<7);c=rotl(c+b,17)*0x94D049BB133111EBull;
    d^=c>>11;e=(e+d)*0xD6E8FEB86659FD93ull;f=rotl(f^e,23)+a;h+=f/((k&1023)+3);
  }
  return mix(mix(mix(a,b),mix(c,d)),mix(mix(e,f),h));}
#define CW (1u<<16) /* 512 KB */
static u64 cachek(u64 it,u64*m){
  for(u64 i=0;i<CW;i++)m[i]=i*0x9E3779B97F4A7C15ull;
  u64 p=1,h=0;
  for(u64 k=0;k<it*4;k++){
    for(u64 i=0;i<CW;i+=4){m[i]+=m[(i+k*8+5)&(CW-1)];m[i+1]^=m[i]>>3;m[i+2]+=m[i+1]*5;m[i+3]^=m[i+2]<<1;}
    for(int i=0;i<8000;i++){p=(m[p&(CW-1)]^(p*31+i));h+=p;}
  }
  for(u64 i=0;i<CW;i++)h=mix(h,m[i]);
  return h;}
/* mode 0=FP 1=inteiros 2=cache */
API u64 px_cpu(int mode,int isa,u64 it,void*buf){
  if(mode==0)return isa?fp_avx(it):fp_sse(it);
  if(mode==1)return intk(it);
  return cachek(it,(u64*)buf);}
API u64 px_ref(int mode,int isa){return mode==0?(isa?REF_AVX:REF_SSE):mode==1?REF_INT:REF_CACHE;}
API u64 px_iters(int mode){return mode==0?ITF:mode==1?ITI:ITC;}

/* ---- memoria ---- tipo 0=constante 1=endereco 2=aleatorio 3=bit a andar 4=constante alternada */
static inline u64 pat(int t,u64 s,u64 i){
  switch(t){case 0:return s;case 1:return i*8+s;
    case 2:{u64 x=(i+s)*0x9E3779B97F4A7C15ull;x^=x>>29;return x*0xBF58476D1CE4E5B9ull;}
    case 3:return 1ull<<((i+s)&63);default:return (i&1)?~s:s;}}
API void px_fill(u64*p,u64 n,int t,u64 s,u64 base,u64 inv){
#define F(T) case T:for(u64 i=0;i<n;i++)_mm_stream_si64((long long*)p+i,(long long)(pat(T,s,base+i)^inv));break;
  switch(t){F(0)F(1)F(2)F(3)F(4)} _mm_sfence();}
typedef struct{u64 idx,exp,got,again;}Rec;
static __attribute__((noinline)) u64 bad(u64*p,u64 i,u64 base,u64 e,u64 v,Rec*r,u64 max,u64 c){
  if(c<max){_mm_clflush(p+i);_mm_mfence();r[c].idx=base+i;r[c].exp=e;r[c].got=v;r[c].again=*(volatile u64*)(p+i);}return c+1;}
/* verifica; se wr!=0 escreve o inverso no mesmo sitio (inversoes moveis). down=1 percorre ao contrario */
API u64 px_check(u64*p,u64 n,int t,u64 s,u64 base,u64 inv,int wr,int down,Rec*r,u64 max){
  u64 c=0;
#define C(T) case T: if(!down)for(u64 i=0;i<n;i++){u64 e=pat(T,s,base+i)^inv,v=p[i];if(__builtin_expect(v!=e,0))c=bad(p,i,base,e,v,r,max,c);if(wr)p[i]=~e;}\
  else for(u64 i=n;i-->0;){u64 e=pat(T,s,base+i)^inv,v=p[i];if(__builtin_expect(v!=e,0))c=bad(p,i,base,e,v,r,max,c);if(wr)p[i]=~e;} break;
  switch(t){C(0)C(1)C(2)C(3)C(4)} return c;}
