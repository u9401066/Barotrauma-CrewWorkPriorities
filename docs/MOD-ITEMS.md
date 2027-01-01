# Items from other mods

[繁體中文](MOD-ITEMS.zh-TW.md)

CWP keeps no list of item names. When the game has loaded, it reads the definition of every item in every enabled
package (vanilla and each mod) and sorts the items by what they do: their components, tags, status effects, recipes and
treatment data. A modded rifle, bandage, diving suit or locker is used the same way as the vanilla one it resembles,
as long as its author defined it the way vanilla defines that kind of item.

This page goes through each area: what CWP looks at, what works without any setup, how to add or correct something
yourself, and what is not automatic. The settings are in `priorities.xml`, the medical knowledge in `medical.xml`;
both files carry full notes in Traditional Chinese. The console commands named here are listed at the end.

**Where does CWP learn what a modded item does, and what can you correct?**

```mermaid
flowchart LR
    PK["Enabled packages:<br/>Vanilla + each mod"] --> DF["Item definitions: components, tags,<br/>status effects, recipes, treatment data"]
    FX["ContentFixes: repairs in memory<br/>(every machine with CWP)"] --> DF
    DF --> CL["Sorted by what they do: weapons, medicine,<br/>tools, diving gear, power, storage"]
    MX["medical.xml: one Pack mod=… per mod,<br/>Avoid rows"] --> CL
    NT["Neurotrauma's plugin<br/>(while it is enabled)"] --> CL
    PS["priorities.xml / settings.xml:<br/>Weapon, Carry, Wear, Job"] --> CL
    CL --> WK["Tool performance and compatible supplies"]
    CL --> BT["Bots' decisions<br/>(server or single player)"]
    CL --> RP["cwp_catalog, cwp_medical,<br/>cwp_meditems, cwp_compat"]
```

## Rules that hold everywhere

- Wherever a setting takes `items`, each entry can be an item identifier or a tag. An entry that matches nothing
  loaded is reported as a settings warning (console, `cwp_status`, and `cwp_catalog`'s "設定警告" section).
- `mod="A,B"` and `notmod="A,B"` on `<Carry>` and `<Wear>`, and `<Pack mod="A,B">` in `medical.xml`, name a mod by its name in the
  mod list (ignoring case), its Workshop number (which a renamed upload keeps), or, for a mod CWP knows, the `key` of its
  `integration.xml` (`neurotrauma`). The core game's package is `Vanilla`.
- Bots take things only from the crew's own sub: the main sub, and subs of the same team docked to it (shuttles,
  drones). Never from someone else's hands, never cargo-mission items or store goods, and never from an outpost, except
  for the upkeep of the crew's own outpost (section 10).
- The bots' decisions run where the bots are simulated: on the server, or in single player. The repairs of broken
  definitions (section 9: protections, skill bonuses) run on every machine with CWP (not in PvP or a
  tutorial, which CWP leaves alone), so a client's tooltips show the
  repaired values; only the extinguisher's added effect is server-side.

## 1. Medical items

**What CWP looks at.** For every affliction, CWP builds a list of what treats it from four sources:

1. **`medical.xml`.** One `<Pack mod="…">` block per mod, read only while a package of that name is enabled. It holds
   what a mod does in code and no item states (Neurotrauma's casts, drainage, surgery), corrections to what items
   claim, and the other rows described below. The shipped file has packs for Vanilla, Neurotrauma CS, Deep sea
   Warfare, Artifacts and Ruins Enhanced, NT Medical Records, NTCS Mission Expansion and NTCS Gene Adaptation; 2.21.1
   added Enhanced Armaments, EK Mods - Definitive Edition, Improved Husks and Barotraumatic.
2. **Neurotrauma itself**, while it is enabled: what its suture and drainage close, its blood packs and the wrenches
   it sets dislocations with, read from its plugin at run time. Items of Neurotrauma's package, of add-ons registered
   with it, and items it runs code for count as Neurotrauma's own.
3. **The item's own declaration** (`SuitableTreatment`, by affliction identifier or type), the data vanilla bots
   use.
4. **The item's own effects** (自動判讀, `<Medical derive="true">`): an item with no declaration and no row is read the
   way vanilla's health interface applies it. What its `OnUse`, `OnSuccess` and `OnTreatment` status effects reduce on
   the patient (target `UseTarget`, `Limb` or `NearbyCharacters`), times the effect's duration when it has one,
   becomes its value on vanilla's scale, at most 100; what it adds that harms counts against it.

**How they are ranked.** Vanilla's rescuer scores the items it can get for the affliction it is treating. CWP edits that
list per patient and per limb. A `medical.xml` row for the same item and affliction replaces the item's own
declaration, with its conditions. Items fall into four kinds, highest first: `medical.xml`, Neurotrauma's own, and
items that only claim afflictions of their own package or of vanilla; then **other mods' items** (an item claiming an
affliction that another mod defines or overrides, such as any bleeding item while Neurotrauma replaces bleeding);
then **derived** items. When the bot can get a higher-ranked item for the same affliction, a lower one scores at most
`foreignweight` (0.6) or `derivedweight` (0.5) times that item's score. When nothing higher can be had, it is used at
its full value.

**The skill gate.** A `medical.xml` row with `skill="medical:40" strict="true"` is used only by someone with that skill
(or `easedskill` while one of `eased` is on the patient); `medic="true"` rows only by the medic or the acting medic. A
derived item whose component has a `RequiredSkill` is strict the same way: only someone who passes vanilla's roll for
sure uses it. One whose component checks several skills is not derived at all: vanilla's roll averages them, so passing
one doesn't make it sure. A step before a treatment (the bandage before a cast) is only taken by someone sure of that item's own
skill check. Items with only a declaration have no extra gate; vanilla's own roll applies.
Since 2.22.10.2 a `<Treat>` row's skill comes from the item's own `SkillRequirementHint` when the row gives none;
`medical.xml` keeps only stricter or other-skill values (`cwp_medical` prints the old and new table).

**Learning that a treatment does nothing** (`<Medical learn="true">`). Every item a CWP bot applies is judged `settle`
seconds later (8 by default; longer for an item that acts over a duration, up to 30). It worked if the affliction fell
at least 5 % of its strength (at least 1) below where its own course would have taken it, or if a state the item is
known to make appeared. Two applications at different moments, of the same item against the same affliction, that did
nothing (and none that worked) end its use against that affliction for the round. Nothing is concluded when two items
were given for the same thing at once, the patient was hurt again meanwhile, the user might have failed the item's
skill check, or the item is a reusable device.

**Watching small wounds** (`<Watch>`, rows `<Watch affliction below turns within recheck unless>`). Only afflictions
listed in `medical.xml` are watched instead of treated; the shipped rows are in the Neurotrauma pack. A watched wound is
treated as soon as it reaches `below`, rises, would reach `turns` within `within` seconds, stops shrinking for
`recheck` seconds, or the patient is in danger, down, an escort passenger, or (with `players="false"`) a player.

**The last-dose reserve** (`<Watch reserve="1">`). When only that many of a medicine are left aboard, they go only to a
patient in danger, down, serious by Neurotrauma's vital signs, treated under a player's first-aid order, or with a
wound that isn't healing by itself right now: not listed, at or past `turns`, rising, due to reach `turns` within
`within`, under its `unless`, or no longer shrinking. Reusable devices never count.

**The ban list** (`<Ban item why store loot>` in a pack, `<Bans>` in `priorities.xml`). A banned item is never used,
fetched, carried, restocked, crafted or asked for by any bot, and counts as zero aboard everywhere (a banned husk cure
included: it isn't counted, crafted or fetched as one). Stores stop offering
it (`store`), and the round start stops placing it in containers (`loot`). What already exists stays: once a round the
console lists where it is, and the medic may deconstruct it for an ingredient. A ban does not remove the item from the
game, hide its fabricator recipe, or touch starting crates, job equipment, creature loot or mission rewards. A row for
an item that isn't loaded is ignored without a warning. `<Avoid item limb why>` only stops its use as a treatment
(there, or anywhere when no limb is given); the item keeps its other uses.

**Crafting and salvaging medicine** (`<Medical craft chains salvage salvagemax salvagewait>`). In peace a free medic
makes what is short: the kit (`medical.xml` rows that need no surgery, `kit="N"` per item or `<Medical kit>`; with
Neurotrauma also the blood bank's packs and cartridges) and whatever a patient needs now that nothing aboard gives.
Recipes are the fabricators' own. A missing ingredient is made first (one level down) or had by deconstructing
something a `<Salvage item tag keep>` row lists (or a banned item). Never salvaged, listed or not: weapons, ammunition,
tools, diving gear, tanks, batteries, anything worn, powered or holding things, medicine (unless banned), mission items, store goods,
precious tools, anything someone carries, and anything above `salvagemax`.

**By type, and checked against the item's effects** (2.21.1). Vanilla's `ReduceAffliction` (and Neurotrauma's code,
which calls vanilla's `ReduceAfflictionOnLimb`) matches an affliction's identifier *or* its type, so an item that lowers
`burn` also lowers every affliction of type `burn` (Enhanced Armaments' Ignis Latex Burns, EK's frostbite). A row
`<Treat item="ointment" type="burn" from="2" forbids="burn:50" …/>` is put on every affliction of that type except the
one named `burn` itself, those in `except="…"`, `<Ignore>`d ones, symptoms and any affliction that already has a row for
that item; `cwp_medical` lists where each went. With `<Medical verify="true">` an item's declaration is checked against
its own effects as vanilla applies them: one they don't back is not used, and one whose effects only reach the user
(a `target="Character"` effect: the UNSC Hemostatic Foam) is used on oneself only; neither is ever named as missing.
Items Neurotrauma runs code for count as backed. `cwp_medical` lists them under "宣告不實". `<Ignore>` also means a bot
never uses an item only for that affliction. An item that by itself hurts whoever is near it (an Always effect on
nearby characters: the Ignis Latex Canister) is never stored as medicine, and with `<Hazards emitters>` it is found as a
source aboard: nobody stows it, moves it or fetches medicine next to it.

**Adding or correcting it yourself.** Put the rows in a pack named after the mod, as it appears in the mod list:

```xml
<Pack mod="Imaginary Medkits">
  <Treat item="imaginary_splint" affliction="fracturedextremity" effect="40" skill="medical:30" strict="true" kit="false" />
  <Treat item="imaginary_gel" affliction="bleeding" from="999" effect="1" note="the declaration does nothing" />
  <Derive item="imaginary_salve" affliction="burn" effect="30" />
  <Derive item="imaginary_tonic" use="false" why="makes people fall asleep" />
  <Avoid item="imaginary_powder" why="explodes when used on someone" />
  <Watch affliction="imaginary_rash" below="20" turns="40" within="60" why="heals by itself" />
  <Ban item="imaginary_pill" why="does nothing under Neurotrauma" store="false" />
</Pack>
```

`from="999"` cancels a declaration (the row replaces it and is never reached). `<Treat>` makes any item usable, derived
or not; `<Derive>` only corrects or switches off an item the derivation uses. The full attribute list of every row is
at the top of `medical.xml`.

**Limits.** The derivation refuses, and says why in `cwp_meditems`: items Neurotrauma runs code for, items the health
interface can't use, weapons, explosives, items tagged `poison`, items that aren't medicine (no `medical`, `chem` or
`syringe` tag and not in the Medical category: food, plants, seeds), items that must hold something first, items that
only reach the user, items whose component checks several skills, effects under conditions it can't evaluate (a
threshold on the affliction it treats, such as `lt 75`, counts as one; only "present" and "absent" are read), items that
leave a buff or a protection that never wears off, stimulants (more buff than benefit), and items whose harm is at least
half of what they treat (a harm that never wears off counts twice). A derived item is not used on an affliction while it
heals by itself (from 0 up through the ranges of its definition that lower it; one that does so up to its maximum, never),
nor on one its mod keeps from bots (treatment threshold above the maximum), by identifier or by type. Derived items are
used only by CWP's own bots, are never in the kit, never crafted and never named as missing; one switched off is gone
from every list as soon as the settings reload. `<Carry treats>` and
`<Need treats>` find substitutes only among items that declare their treatment. Surgery, beds and multi-step
procedures come only from `medical.xml` rows (shipped for Neurotrauma).

**Surgical kits and tools of other mods (2.22.10.2).** With Neurotrauma, a surgeon counts a kit the way Neurotrauma
does (`NtBridge.KitCarried`: its own `surgerykit`, and a mod kit Neurotrauma accepts, such as Medkits Assorted's,
Ref R157). The kit's tools come from Neurotrauma's button table, the surgery tools from its `surgerytool` tag
(`<SurgeryRules lockalso>` adds untagged ones). A mod declaration whose key matches no loaded affliction (Enhanced
Armaments' comma-joined keys) is derived from the item's effects instead. Every copy is taken through one supply rule
(locked, the other side of the dock, the station's, by a hazard, in someone's hands), so a mod's locked cabinet is
respected the same way as vanilla's.

## 2. Weapons and ammunition

**What CWP looks at.** An item with a `RangedWeapon` or `MeleeWeapon` component is weapon-like. It is handed out when its
combat value (the component's `combatpriority`) is at least `<Armory mincombat>` (30) and it isn't `Throwable`.
Ranged weapons rank by that value. Melee weapons rank by the higher of that value and a score from their own attack:
wounds and burns in full, bleeding half, a second of stun as 20, anything else a quarter; half per hit and half per
second; capped at 49, below the guns. Ammunition is the weapon's own `RequiredItem(s) type="Contained"` (read the way
vanilla reads it: `items`, `item`, `identifiers`, `tags`, `identifier`, `tag`, and the `excluded…` lists), kept to
what its magazine slot accepts when that leaves anything. Without one, a ranged weapon's ammo is guessed from its
magazine slot, skipping attachment slots (flashlights, scopes).

**What works out of the box.** Weapons of any mod are issued on boarding and kept as a sidearm in peace (profiles
with an `<Arm>`), and escorts take them along. A gun counts by how well it is supplied: loaded, spare ammo carried, and what can still be fetched aboard. A
strong gun with one magazine loses to a weaker one with plenty, and an empty gun with nothing to reload it is worth
nothing. Magazines count by the rounds left in them, spent ones not at all, and a round inside a magazine of the same
gun is not a spare of its own.

**Tiers (2.25.0).** With `<Sidearm peace="sidearm">` (default) a weapon is worn in peace, kept in the armory, or left
alone, by its definition and not by its mod:

| Tier | What it is | When a bot has it |
| --- | --- | --- |
| Sidearm | A gun held in one hand that goes into a backpack slot; a gun tagged as a pistol that is aimed with both | Always, loaded, with `ammo` spare stacks |
| Heavy | Held with both hands, too big for a backpack slot, or a one-handed gun as strong as a submachine gun (combat value 75 and up) or a shotgun (80 damage a shot) | Drawn for a boarding, a station attack, an escort or sortie, a hostile craft closing (`heavyfor`), or an order to fight; back with its rounds afterwards |
| Special | Its usual round bursts (200 px and wider), breaks walls or burns; a stunner; hardly any damage; combat value 0 | Only when `<Arm items>` names it or a player hands it over |
| Melee | No ranged component | When there is no gun |

The usual round is the plain bullet when the gun takes one: a rifle with a grenade launcher under the barrel is a rifle.
`cwp_weapons` lists every loaded weapon with its tier and the reason; `tools\inspect.ps1 weapons` makes the same table for
every installed mod without the game.

**Turret ammunition.** A turret's loaders are the containers linked to it that its link rules allow; its ammo is
whatever those containers accept. A free crewmate brings ammo to a manned turret below half a load, and the gunner
waits up to 25 s for it. In peace `<AmmoStock>` keeps loaders that take items tagged `ammobox`: it tops loaded boxes
up from leftovers, swaps spent boxes (below `<Gunnery lowammo>`) for one at least 90 % full, merges leftovers,
recycles empty boxes with any recipe that takes an empty box (condition at most 10 %), makes new boxes from materials
only with `make="auto"` and no empty box to recycle, keeps `reserve` boxes per loader slot, and scraps empty supply
crates at the deconstructor (`scrapcrates`).

**Rounds kept for something big (2.26.0, `<PreciousRounds>`).** Vanilla loads the round with the highest `botpriority`,
whatever is outside, and its loading order the nearest one. CWP keeps a round for a boss or an enemy vessel when every
recipe for it needs an item filed as `category="Material,Alien"` (physicorium, dementonite, fulgurium and incendium; also
one step further down, as in a nuclear shell), or when one shot costs at least 4 times the cheapest shot the same loader
takes that needs no blueprint, and the box or shell costs at least 250 marks. A shot's share of a box is read from the
box's `OnUse` effect (`condition="-0.5"`: 200 shots). `botpriority="0.5"` or less stays what it is, the last choice. The
round goes in when a boss or an enemy vessel is about, when no plain one is aboard (in a fight once the gun is less than half full), when
the gun runs dry in a fight and it is clearly nearer than a plain one, or when a player loads it. For a boss the crew fetches the kept rounds with a `botpriority` above
1; without one, those that hit at least 1.1 times as hard as that cheapest shot (its afflictions and its burst together). A round
whose burst reaches 1,000 px or more counts as a nuclear one: without a `botpriority` it gets vanilla's 0.2 for those. A mod's
plain rounds need nothing; if a cheap round is kept by mistake, its price is far above the plain one's.

**What the fire rules read from a weapon.** The barrel position and rotation, vanilla's skill-dependent spread, the
projectile's own spread and pellet count, its hitscan range, `friendlyfire="false"` (such rounds pass teammates),
how many targets it pierces, and the largest damaging explosion of the loaded round. A weapon firing a round every
0.25 s or faster fires in bursts of 3 to 6 rounds by skill. A bot fires only when at least `<CloseCombat minhit>`
(0.15) of its cone lands on the enemy, unless the enemy is within 2.5 m or holding it. Melee swings use the weapon's
reach.

**Adding or correcting it yourself.** In `<Armory>` (or at the top level of `priorities.xml`):

```xml
<Weapon items="somemodrifle" score="80" ammo="somemodmagazine" />
<Weapon items="somemodflaregun" exclude="true" />
<Weapon items="somemodspear" weapon="true" />
<Weapon items="somemodpistol" tier="sidearm" />
```

`tier` is `sidearm`, `heavy`, `special` or `melee`. A correction for one mod's weapons can ship as the same element
inside `Integrations/<Mod>/integration.xml`; the player's own facts (below) win over it, and settings.xml over both.

`<Arm items="…" prefer="list">` restricts a profile to certain weapons in that order.

**Limits.** Weapons in cabinets that need an ID card are only handed out by someone who can open them. A guessed ammo
type can be wrong: `cwp_catalog` marks it `推測`. Loaders that take no item tagged `ammobox` (railgun shells, depth
charges) get ammo brought in combat but aren't stocked in peace.

## 3. Tools and repairs

**What CWP looks at.** Tool tags: every tag a `Repairable` asks for in any loaded item, plus `weldingequipment`,
`cuttingequipment`, `fireextinguisher`, `handlocker`, `mobileradio`, `wrenchitem`, `screwdriveritem`, `wrench`,
`screwdriver` and `crowbar`. Welding fuel by `weldingtoolfuel`, batteries by `mobilebattery`, fuel rods by
`reactorfuel`, extinguisher brackets by `extinguisherholder`.

**What works out of the box.** The default profiles carry `wrenchitem` and `screwdriveritem` by tag, so any mod's tool
with those tags counts. Among them the faster one (`addedrepairspeedmultiplier`) is preferred, and one tool with both
tags replaces two.

**Adding or correcting it yourself.** `<Carry>` and `<Wear>` take identifiers and tags:

```xml
<Carry items="weldingtool,weldingequipment" count="1" prefer="performance" upgrade="true" fill="weldingtoolfuel,mobilebattery" priority="44" />
```

- Without `prefer`, earlier entries in `items` win. `prefer="value"` ranks by price and quality instead.
- `upgrade="true"`: a strictly better one aboard is fetched and the old one goes where the new one was (worn gear: not
  while diving gear or a bag with things in it is worn).
- `fill`: what the tool must hold. Only what this tool can contain is used (fuel for a gas welder, a cell for an
  electric one). It is refilled once nothing in it is above `fillmin` % (10), with one at least `fillmin`+1 and at
  least 50 % full.
- `<Precious items="…">`: tools only taken in a crisis. A precious tool counts for a `<Carry>` only when listed by its
  identifier.

**Why some tools are listed by identifier.** A tag is shared by everything that carries it: modded jetpacks and repair
packs also carry `weldingequipment` and can't close a breach, and `cuttingequipment` includes ancient weapons. With
`prefer="performance"` the first ID defines the reference tool. Only portable tools with matching work direction and a listed input qualify. The score weighs hull work, the relevant quality bonus, range and declared consumption. Remaining fuel affects pickup and refills only. Use `fill`
with `weldingtoolfuel`, not `weldingfuel`: EK's metal foam canister is tagged `weldingfuel`. The "工具" section of
`catalog.txt` lists which items each tag includes.

**Limits.** A tag that is too broad pulls in the wrong items; name the item instead. Restocking only happens aboard.

## 4. Diving gear and oxygen

**What CWP looks at.** Vanilla's tags: `deepdiving` (suits), `lightdiving` (masks), `diving`, `oxygensource` (tanks),
`refillableoxygensource` (tanks the shelves refill), `scooter`, and the gear's pressure protection as vanilla
computes it.

**What works out of the box.** Suits are chosen by vanilla's depth rule first, then by the walk to them, with extra
cost for a nearly empty tank or a flooded room. A worn tank is swapped when it is nearly empty or would run dry within
a minute. In the water a bot doesn't go deeper than its worn gear's pressure protection minus
`<Hazards depthmargin>` (50 m). Scooters of any mod are used on CWP's routes when charged.

**What the player keeps.** While a player aboard has no suit on, the most expensive `deepdiving` suits, one per such
player, are the bots' last choice (a cost, never a ban).

**Adding or correcting it yourself.** Nothing to configure; a modded suit needs vanilla's tags. `<Need>` in
`<Readiness>` can change what the departure check counts.

**Limits.** Gear without these tags is not diving gear to CWP. A mask never protects against pressure.

## 5. Power

**What CWP looks at.** Cells by `mobilebattery`, charging docks by `batterycellrecharger`, tank shelves and oxygen
generators by `oxygentankrefiller`.

**What works out of the box** (`<Recharge>`). In peace an idle bot takes any pickable gear (not a bag) whose tank or
cell is below `below` % (60), puts in one at least 90 % full, and takes the spent one to a dock or shelf. Carried
gear with an empty battery slot gets a cell. Spent tanks and cells in cabinets go to the docks through storage.

**Adding or correcting it yourself.** `fill="mobilebattery"` on a `<Carry>` keeps a tool charged.

**Limits.** Only tanks tagged `refillableoxygensource` and cells tagged `mobilebattery` are swapped; docks and
shelves without their tag aren't used. The sub's own batteries are vanilla's `chargebatteries` order (an engineer's
`<Task>`).

## 6. Storage and tidying

**What CWP looks at.** Storage is any interactable container of the crew's sub tagged `container`, `locker`, `crate`,
`cargocontainer`, `suppliescontainer` or `weaponholder` (crates on a shelf or pallet included: those take what no cabinet has room for; never a mission's; and a `mobilecontainer`, a toolbox or medical box, that lies in one of them). Each belongs to a zone: by room
name (`med`, `reactor`/`engine`/`electrical`, `command`/`bridge`, `airlock`/`dock`, `armory`, `cargo`/`stowage`/
`storage`), else by a device in the room (fabricators, deconstructors, reactors, engines, the nav terminal, docking
ports, containers tagged `medcontainer`, `toxcontainer`, `divingsuitcontainer`, `oxygentankcontainer`, `weaponholder`,
`securecontainer`, `ammoboxcontainer`, `railgunammocontainer`), else the nearest device within `range` (6 m).

**What is put where.** Items by what they are: medicine and the Medical category to medical; diving gear and oxygen to
the airlock; weapons to the armory; tools, welding fuel and materials to the workshop; fuel rods, cells, fuel and
electrical parts to engineering; turret ammo and ammo for recognised weapons to the armory. Vanilla's container labels
still win; the zone decides among unlabelled lockers.

**Items that can't be stowed.** Vanilla's cleanup skips items that name no preferred container (most modded items).
`<FloorSweep>` takes those, and anything else left on the floor for `settle` seconds, to a cabinet of their zone. It
skips items marked not to be cleaned up or for deconstruction, wired or attached items, turret ammo while an ammo
shelf has room for it, rooms on fire or more than half flooded, and leaves a kind alone for 20 minutes after it failed
three times in a row. Empty ammo boxes and supply crates are `<AmmoStock>`'s. Its report lists what no cabinet has
room for (a full suit locker, say).

**Limits.** A container without one of the storage tags is not storage. `cwp_storage` shows each cabinet's zone and why.

**Armour in a fight (2.21.3).** The combat loadout rates single-slot head, outer and inner wear by its `<Wearable>`'s
damage modifiers against the fight's hostiles (an item also held in both hands, like Enhanced Armaments' vests, by its
worn slot); speed and the weapons skill count over the whole body. Worn armour over several slots at once (a full
uniform such as Deep Sea Warfare's coalition enforcer uniform) is left on. Limit: vanilla pushes a modifier with
`deflectprojectiles="true"` back towards 1 by the round's `penetration` (Limb.AddDamage); the rating doesn't, so a
deflecting rig is rated above a plain vest against armour-piercing guns (penetration 1). A ranking may flip there.

## 7. Fabrication and deconstruction

**What CWP looks at.** The recipes each fabricator of the crew's sub knows, as loaded from every package. A recipe is
skipped when it costs money, is traitor-only, isn't learnt yet, or has reached its limit.

**What works out of the box.** One batch crew-wide at a time, at the nearest free fabricator, with ingredients the bot
may take (its own, stored aboard, or left in a fabricator or a deconstructor's output). What is made: turret ammo
boxes (section 2), the husk cure (the item treating `huskinfection` best, `<Husks craft>`), and medicine (section 1).
A medic doesn't start a medicine batch that its skill would stretch beyond 300 s. Deconstruction: the medic's salvage
runs (section 1) and empty supply crates (`<AmmoStock scrapcrates>`); nothing else.

**Limits.** Nothing is bought. Outputs a deconstructor gives at random, outputs that need a second item, or outputs
that come out worn don't count as a way to get an ingredient.

## 8. Jobs, profiles and orders of other mods

**What CWP looks at.** The character's job identifier, its name, and the orders loaded from every package.

**What works out of the box.** A job without a `<Job>` line works like the listed job with the same **main skill** (2.27.0; the
skill its definition marks `primary`): a mod's armourer with weapons gets the security officer's profile, a field surgeon with
medical the doctor's. Without a main skill, or with one no listed job has, it gets the `<Default profile>` (`general`). Any order of any
mod can be a `<Task order="…">`; unknown orders, report orders and `<ManualOnly>` orders are refused with a warning.
`cwp_catalog` lists every order with its package and whether it can be automatic, and every job with its profile.

**Adding or correcting it yourself.**

```xml
<Job identifier="pilot" profile="gunner" />
<Profile id="diver" inherit="crew">
  <Task order="somemodorder" option="someoption" />
</Profile>
```

A `<Job>` for a job that isn't loaded is kept and reported once; it takes effect when the mod is enabled.

**Limits.** With `disableunlisted="true"` (the default), an automatic objective that belongs to an order not in the
bot's profile is switched off; list a mod's order to keep it.

## 9. Definitions repaired at runtime, and what is only reported

**Repaired** (`<ContentFixes>`, in memory, nothing on disk; each repair is said once in the console and listed by
`cwp_compat`):

- `wearables`: a damage modifier (clothing, armour, limbs) with an affliction identifier in `afflictiontypes`, or a type
  in `afflictionidentifiers`, protects against nothing; the entry moves to the right list. An entry valid where it is,
  or valid in neither, stays. The identifier list is never emptied: when its only entry moves, it stays there as well
  (vanilla reads an empty identifier list as "every affliction" on its own, and a creature with `damage` 0 on every limb
  would count as immune to fire).
- `skillaliases`: a skill bonus for a skill no job has is re-keyed through the alias list (`medic=medical,…`) only when
  the alias is a real skill and the item has no bonus for it yet.
- `extinguisher`: an extinguisher whose override lost vanilla's effect on a burning person gets it back (15 burning a
  second off whoever it sprays).

**Reported, not repaired:** skill bonuses with no alias (in `cwp_compat`); other mods patching the same game methods,
C# and Lua (`[CWP 相容]` at the first round, `cwp_compat`); a Neurotrauma version whose members or ids moved
(`[CWP 相容] Neurotrauma …` every round); other mods' medical items and derived items (a console line each round);
wrong ids in `medical.xml` (`cwp_medical`); items aboard that irradiate from inside a container (`<Hazards aboard>`).

## 10. Submarines and stations of other mods

- **Turrets:** found the way vanilla's "operate weapons" order finds them, with the controller (periscope) linked to
  each; a turret without a linked controller is not manned. Re-scanned every 10 s.
- **Beds for surgery** (Neurotrauma only): an item whose `OnNotContained` or `Always` effect on `NearbyCharacters`
  gives the `<Station state>` of `medical.xml` is a bed, whatever its name, with that effect's range, in the same room.
- **Lockers:** section 6. **Exits:** doors and hatches to the sea with a button, open shafts (not a docking port's hatch: only docking opens it).
- **Docked subs** of the same team that aren't outposts count as part of the crew's sub.
- **Outposts** never count as the crew's sub. At the crew's own Home & Harbor station (`<Home>`, `<Refuel>`),
  every machine tagged `refuelableitem` whose fuel slot lets bots refill it (oxygen
  dispensers, generators, any mod's) is refilled from the station's own spares, with what its own containable rules
  accept; the sub's spares only for a life-critical oxygen swap while docked, above the sub's readiness minimum. The
  sub's own such machines only while its air is at stake (`<Refuel sub="critical">`). NPC outposts are left alone.

## Correcting one fact

CWP reads what an item is good for from its definition, and sometimes the definition misleads it. Put the correction into a file of
your own: `ModConfigs/CrewWorkPriorities/facts/`, any name ending in `.xml` (the folder, with an `example.txt`, is made when you
first host or start a round). An update of CWP never touches it, and you can hand the file to others. Read by the host, or in single
player, with the settings and at each round's start; `<Facts player="false">` leaves it out.

```xml
<Facts>
  <Weapon items="somemodrifle" score="75" tier="heavy" />
  <Pack mod="Imaginary Medkits">
    <Treat item="somebandage" affliction="bleeding" effect="40" />
  </Pack>
  <Role items="somemodkit" is="medical" />
</Facts>
```

| Element | As in | Who wins |
| --- | --- | --- |
| `<Weapon>` | section 2 | settings.xml, then this folder, then what CWP ships |
| `<Pack mod>` | `medical.xml` (no `mod`: always) | this folder comes first: `Treat`, `Avoid`, `Derive`, `Ban` and the rest |
| `<Role items is>` | what a mod's adapter declares: `medical`, `weapon`, `ammunition`, `armour`, `suit`, `valuable`, `tool` | this folder replaces it |

A file that can't be read is left out with a warning; an unknown element, role or id is a warning too, and the rest counts.

## Checklist for mod authors

To have bots use your item:

- **Medicine:** declare `SuitableTreatment`, or leave it undeclared with `ReduceAffliction` in `OnUse`/`OnSuccess`
  effects on `UseTarget` or `Limb`, a `medical`, `chem` or `syringe` tag, health-interface use, the skill on the
  component, and side effects below half the benefit. With Neurotrauma, a declaration for an affliction it overrides
  ranks below its own items; a `<Pack mod>` block in `medical.xml` vouches for it.
- **Weapons:** a `RangedWeapon` or `MeleeWeapon` with `combatpriority` of 30 or more, and a `RequiredItems
  type="Contained"` naming the ammo that the magazine slot accepts.
- **Turret ammo:** tag boxes `ammobox`; a recycle recipe takes the empty box at condition 10 % or less.
- **Tools, gear, power:** vanilla's tags (`wrenchitem`, `screwdriveritem`, `weldingequipment`, `deepdiving`,
  `lightdiving`, `oxygensource`, `refillableoxygensource`, `mobilebattery`, `scooter`, `fireextinguisher`), and the
  dock and shelf tags `batterycellrecharger`, `oxygentankrefiller`.
- **Storage:** containers tagged as in section 6, items in the right category.
- **Clothes:** identifiers in `afflictionidentifiers`, types in `afflictiontypes`, skill bonuses for real skills.

## Checklist for players: an item isn't being used

**A bot never uses an item: what do I type, in what order, and when do I stop?**

```mermaid
flowchart TD
    S["Item never used"] --> M1["1 cwp_meditems word<br/>(medical items)"]
    M1 -->|"kind or reason shown: banned,<br/>avoided, value, skill"| FX
    M1 -->|"not medical, or no reason"| M2["2 cwp_catalog → catalog.txt"]
    M2 -->|"tool"| TK["Check work direction, pocket fit, inputs and claims"]
    M2 -->|"not recognised, no ammo,<br/>combat value below 30"| FX
    M2 -->|"recognised"| M3["3 cwp_medical → medical.txt"]
    M3 -->|"宣告不實, wrong id,<br/>a ban row in force"| FX
    M3 -->|"nothing wrong"| M4["4 cwp_medreport"]
    M4 -->|"「沒效，這一局停用」"| FX
    M4 -->|"nothing"| M5["5 cwp_status, cwp_ready, cwp_storage,<br/>cwp_compat; cwp_trace for each job change"]
    M5 -->|"still unclear"| RP["Report it with the console log"]
    FX["Stop: the reason is found. Correct the setting or data<br/>(priorities.xml, medical.xml, the Pack mod name),<br/>move the item, or ask the mod author (checklist above)"]
```

1. `cwp_meditems <word>`: every medical item matching a package, name or id, its kind (banned, avoided, `medical.xml`,
   Neurotrauma, declared, derived) and value, or why it is not used, and what was learnt about it this round.
2. `cwp_catalog`: writes `catalog.txt` with the weapon recognition (handed out or why not, ammo and where it came
   from), the item catalog (tools per tag, diving gear, oxygen, cells, turret ammo), orders, jobs and settings warnings.
3. `cwp_medical`: writes `medical.txt`, what treats each affliction and from which source, with `medical.xml` warnings
   and the ban rows in force or not applied.
4. `cwp_medreport`: the crew's health now, other mods' items and what was learnt ("沒效，這一局停用").
5. `cwp_status`, `cwp_ready`, `cwp_storage`, `cwp_compat`; `cwp_trace` logs every change of job and why.

Common reasons: the item is banned or `<Avoid>`ed; its own effects don't lower what it declares, or only reach the user
(2.21.1, see "宣告不實" in `cwp_medical`); it lies next to a source of harm aboard; it lies at an outpost, in a locked cabinet, or in someone's hands;
its combat value is below 30; there is no ammo for it; it is a precious tool; it is the last dose and the patient isn't
in danger; the wound is being watched; it did nothing twice this round; the bot lacks the skill; the `<Pack mod>` name
doesn't match the mod list.
