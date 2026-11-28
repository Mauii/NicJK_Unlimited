#!/bin/bash
# Switch the Naboo test install between two engine builds for A/B tests.
#   engine_variant.sh new|old    new = devgame_naboo/_engine_new, old = devgame_naboo/_bak_before_shared
D="/e/jedi academy modding archive/TaystJK_AI_Claude_Code_improvements/devgame_naboo"
case "$1" in new) S="$D/_engine_new" ;; old) S="$D/_bak_before_shared" ;; *) echo "usage: engine_variant.sh new|old"; exit 1 ;; esac
cp "$S"/nicjk.x86_64.exe "$S"/nicjkded.x86_64.exe "$S"/rd-vulkant_x86_64.dll "$D/"
cp "$S"/nicjk/jampgamex86_64.dll "$S"/nicjk/cgamex86_64.dll "$S"/nicjk/uix86_64.dll "$D/nicjk/"
echo "engine: $1 ($(md5sum "$D/nicjk.x86_64.exe" | cut -c1-8))"
