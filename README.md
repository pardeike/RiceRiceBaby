# Rice Rice Baby

Rice Rice Baby makes RimWorld louder, sillier, and a lot less polite.

It adds rice-themed effects, sounds, mood bubbles, romance chaos, swearing bubbles, and other small absurd touches built for stream-friendly nonsense.

Use it when you want your colony to react with more noise, more attitude, and a few more bad decisions.

----

If you are looking for the Steam Workshop versions:
https://steamcommunity.com/id/brrainz/myworkshopfiles/

For mod support/feedback, visit my Discord:
https://discord.gg/CYnWvrbNhD

Support me with as little as $1:
https://patreon.com/pardeike

## Build From Source

```bash
env -u RIMWORLD_MOD_DIR ./scripts/build-quiet.sh -c Release
./scripts/build-quiet.sh -c Release -p:RIMWORLD_MOD_DIR=/path/to/RimWorld/Mods
```

The first command only builds. The second deploys the mod DLL and its
RimBridge companion as a paired unit to `Mods/RiceRiceBaby` and the sibling
`BridgeTools/RiceRiceBaby` folder. It refuses to deploy while RimWorld is
running. The companion's initial live probe is `ricericebaby/get_status`.

ENJOY
/Brrainz
