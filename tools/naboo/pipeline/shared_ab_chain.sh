#!/bin/bash
# Naboo shared collision tests, back to back: client benchmark full / shared, server benchmark full / shared,
# then a 20-minute bot run with shared collision. Output: naboo/shared_ab.log
R="/e/jedi academy modding archive/TaystJK_AI_Claude_Code_improvements"; T="$R/naboo/tools"; LOG="$R/naboo/shared_ab.log"; : > "$LOG"
say() { echo "== $(date +%H:%M:%S) $*" | tee -a "$LOG"; }
for v in full shared; do
  say "client $v"; bash "$T/collision_variant.sh" $v >> "$LOG"
  BENCH_CMDS="r_tworldStats 1" bash "$T/run_bot_bench.sh" client 1920 1080 coll_$v >> "$LOG" 2>&1
done
for v in full shared; do
  say "server $v"; bash "$T/collision_variant.sh" $v >> "$LOG"
  bash "$T/run_bot_bench.sh" server coll_${v}_srv >> "$LOG" 2>&1
done
say "bot run shared"; bash "$T/collision_variant.sh" shared >> "$LOG"
cd "$R/naboo" && SERVERLOG=2 CLIENTLOG=0 bash tools/bot_test_run.sh 20 run15 >> "$LOG" 2>&1
py tools/bot_test_analyze.py bottests/run15 2>&1 | tail -3 >> "$LOG"
py tools/route_usage.py bottests/run15 ../devgame_naboo/nicjk/botroutes/naboo_theed.wnt 2>&1 | head -24 >> "$LOG"
bash "$T/collision_variant.sh" full >> "$LOG"
say done
