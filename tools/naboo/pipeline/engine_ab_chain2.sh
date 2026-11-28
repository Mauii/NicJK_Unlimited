#!/bin/bash
# Normal Naboo (full .bsp) on the new and the old engine, alternating twice. Waits for a free bench.lock first.
R="/e/jedi academy modding archive/TaystJK_AI_Claude_Code_improvements"; T="$R/naboo/tools"; LOG="$R/naboo/engine_ab2.log"; : > "$LOG"
say() { echo "== $(date +%H:%M:%S) $*" | tee -a "$LOG"; }
start=$(date +%s)
while [ -f "$R/bench.lock" ] && ! grep -q "Naboo Theed port session" "$R/bench.lock"; do
  [ $(( $(date +%s) - start )) -gt 14400 ] && { say "lock still held after 4 h: not run"; exit 1; }
  sleep 60
done
printf 'Naboo Theed port session (local_23c14e0e): old vs new engine on Naboo, 4 client benchmarks\nstarted %s\n' "$(date '+%Y-%m-%d %H:%M')" > "$R/bench.lock"
say "lock taken; busy processes: $(powershell -NoProfile -Command "(Get-Process ffmpeg,nicjk*,nicjkded* -ErrorAction SilentlyContinue | ForEach-Object { \$_.Name }) -join ' '")"
bash "$T/collision_variant.sh" full >> "$LOG"
for run in old3 new3 old4 new4; do
  v=${run%?}; say "$run"; bash "$T/engine_variant.sh" $v >> "$LOG"
  sleep 20; powershell -NoProfile -Command "Get-Process | Sort-Object CPU -Descending | Select-Object -First 8 Name,CPU,@{n='MB';e={[int](\$_.WorkingSet64/1MB)}} | Format-Table -HideTableHeaders | Out-String -Width 120" >> "$LOG"; powershell -NoProfile -Command "\$o=Get-CimInstance Win32_OperatingSystem; 'free MB ' + [int](\$o.FreePhysicalMemory/1024)" >> "$LOG"
  BENCH_CMDS="r_tworldStats 1" bash "$T/run_bot_bench.sh" client 1920 1080 eng_$run >> "$LOG" 2>&1
done
bash "$T/engine_variant.sh" new >> "$LOG"
rm -f "$R/bench.lock"; say done
