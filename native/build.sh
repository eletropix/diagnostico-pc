#!/bin/bash
set -e; cd "$(dirname "$0")"; F="-O2 -ffp-contract=off -msse2"
echo -e '#define ITF 800\n#define ITI 600\n#define ITC 240\n#define REF_AVX 0ull\n#define REF_SSE 0ull\n#define REF_INT 0ull\n#define REF_CACHE 0ull' > refs.h
gcc $F gen.c -o /tmp/gen && /tmp/gen > /tmp/refs.h && mv /tmp/refs.h refs.h
gcc $F gen.c -o /tmp/gen && /tmp/gen check
M="x86_64-w64-mingw32-gcc $F -Wa,-muse-unaligned-vector-move -static -s"
$M -shared pixcore.c -o ../out/pixcore.dll; $M gen.c -Daligned_alloc=_aligned_malloc2 -include wincompat.h -o /tmp/gen.exe -lwinpthread
