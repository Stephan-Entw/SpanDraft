#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include <xmmintrin.h>
__attribute__((noinline)) int compare(volatile double *x) {return *x==0.0;}
int main(){uint64_t b=1; double x;memcpy(&x,&b,8);unsigned old=_mm_getcsr();for(unsigned mode=0;mode<4;mode++){unsigned csr=(old&~((1u<<6)|(1u<<15)))|((mode&1)?1u<<6:0)|((mode&2)?1u<<15:0);_mm_setcsr(csr);uint64_t stored;memcpy(&stored,&x,8);printf("DAZ=%u FTZ=%u ==0:%d bits:%llu\n",mode&1,(mode>>1)&1,compare(&x),(unsigned long long)stored);} _mm_setcsr(old);}
