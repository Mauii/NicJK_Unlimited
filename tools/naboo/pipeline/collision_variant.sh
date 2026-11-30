#!/bin/bash
# Switch the Naboo test install between the full collision .bsp and the shared collision (.bsp + .tcol), for A/B tests.
#   collision_variant.sh full|shared
R="/e/jedi academy modding archive/TaystJK_AI_Claude_Code_improvements"; M="$R/devgame_naboo/nicjk/maps"; V="$R/naboo/export/city/variants"
mkdir -p "$V/full" "$V/shared"
[ -f "$V/full/naboo_theed.bsp" ] || cp "$M/naboo_theed.bsp" "$V/full/naboo_theed.bsp"
[ -f "$V/shared/naboo_theed.bsp" ] || cp "$R/naboo/export/city/shared_test/naboo_theed.bsp" "$R/naboo/export/city/shared_test/naboo_theed.tcol" "$V/shared/"
case "$1" in
  full)   cp "$V/full/naboo_theed.bsp" "$M/naboo_theed.bsp"; rm -f "$M/naboo_theed.tcol" ;;
  shared) cp "$V/shared/naboo_theed.bsp" "$M/naboo_theed.bsp"; cp "$V/shared/naboo_theed.tcol" "$M/naboo_theed.tcol" ;;
  *) echo "usage: collision_variant.sh full|shared"; exit 1 ;;
esac
ls -la "$M"/naboo_theed.bsp "$M"/naboo_theed.tcol 2>/dev/null | awk '{print $5, $NF}'
