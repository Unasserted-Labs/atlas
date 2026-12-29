# Fictional private kiosk rules for comparison only

The two exceptions below simulate local requirements. They do not describe FRAME itself and are excluded from the standalone FRAME specialist. The first edition of the team handbook only targeted locked kiosks.

## Tray surface / kiosk-prohibited

Kiosk policy prohibits web tray surfaces. Ask the owner to reconcile an HTML requirement with the ban on browser startup.

- When `content=html` and `kiosk=true` for the locked kiosk profile.
- Why A local deployment rule prohibits starting a browser from the tray.
- Check Block activation and obtain a reviewed exception before changing this policy.
- Source scripts/frame_benchmark_policy.md#L5-L12

## Web storage / kiosk-ephemeral

The old account isolation rule for locked kiosks requires an ephemeral web storage profile even if the project asks to persist settings.

- When `lifetime=across-launches` and `kiosk=true` for a shared kiosk account.
- Why This profile prohibits browser state surviving process exit.
- Check Confirm a relaunch loses the browser marker. Ask for an owner decision when persistence is also required.
- Source scripts/frame_benchmark_policy.md#L14-L21
