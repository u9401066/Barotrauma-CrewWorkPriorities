# Changelog

This page covers recent releases for Barotrauma 1.15 with LuaCs.
See [2.25.2 through 2.26.2](docs/history/CHANGELOG-2.25-2.26.md) and
[older releases](docs/history/README.md) for earlier changes, including
[the 2.22 overview](docs/history/CHANGELOG-2.22.md).
[繁體中文](CHANGELOG.zh-TW.md)

## [Unreleased]

## [2.28.6] - 2027-01-02

### Added

- Use `cwp_board goals supply` in F3 to see pending gear requests. Crew check for existing orders before asking for a new one.
- Logistics settings can protect worn gifts and adjust the delay after approval or a skip. The default delay is 180 seconds.

### Fixed

- Ore and passenger requests look for a player who can see the panel. Cargo questions can go to another authorized officer. A lost connection allows a new passenger review after 15 seconds and never grants consent.
- Crew distinguish safe placement of requested hand-only items from inventory delivery.
- Crew keep items needed by paused jobs, confirm receipt before reporting a handover and recheck equipment before a swap.
- A qualified medic can leave medical standby for an eligible operation. The usual equipment, patient, safety and player checks still apply.
- On a detached station, an available escort can help a conscious teammate in critical condition. Critical self-aid retries sooner after an interrupted attempt.
- Gunners release threatened controls and can call for cover. A blocked shooter asks a nearby bot to duck or move, or looks for a safe position. Shooting still depends on the actual line of fire and blast radius.
- Under imminent pressure, a protected responder can move a downed patient to a safe adjacent room. A busy doctor elsewhere no longer draws a patient out of a safe medical bay.
- Medical standby interrupts the medic's own routine sidearm pickup. The surgeon checks for player takeover before the first incision and reports unresolved conditions at the end.
- A climber stalled at an open hatch can continue to the next visible, safe waypoint on the same ladder.
- Door and reply checks now use the current door grant and the time a request was withdrawn.

- Automatic cover follows the threatened player and accounts for guards already sent. A brief break in contact allows a guard making progress toward the hatch to finish approaching it. A new player order or a confirmed end to the threat cancels an unnecessary departure.
- Escorts check pressure protection and connected air, retry busy hatch controls, and match ammunition to the selected weapon. A returning guard avoids starting a new upgrade. A continuing guard can renew its own assignment.

## [2.28.5] - 2027-01-01

### Added

- Mod list check saves a baseline on the first single-player or server launch. On later restarts it compares active item and affliction XML for changes to items, recipes and medical effects.
- Use `cwp_mods` for a summary and suggested checks. Open `reports/mod-impact.txt` for this run or `reports/mod-impact-last.txt` for the most recent run with changes.
- If CWP cannot read a mod, it keeps that mod's previous baseline and checks the others. The report excludes scripts and makes no changes to mods.

### Fixed

- Checks cover named item and affliction elements. EK laser cautery causes burns even on success, so CWP leaves it to players. Barotraumatic infestation reports no longer quote the decay rate of individual parasites. Improved Husks warnings explain when calyxanide can reduce black toxin and the risk to symbiotic hosts. Medical Records reports now distinguish campaign saves from temporary records.

## [2.28.4] - 2027-01-01

### Added

- Hover over a purchase or fabrication recipe to compare available base stats with similar gear in use. Turn comparisons off under Logistics.

### Changed

- Urgent medicine production and pickup share the patient's care goal. Routine restocking stays with the clinic.
- Routine prompts wait for the crew's introduction. Urgent requests and muted reports keep their existing flow. Comparison cards leave the reply buttons clear.

### Fixed

- A runner already carrying out a turret supply order gets up to 15 seconds to finish in a safe room after a boss warning. A known breach, flooding, poor air or pressure risk takes priority.
- Runners recheck outpost fuel at claim and pickup. They release the claim if a spare becomes available on board or taking the tank would dip into the outpost reserve.

## [2.28.3] - 2027-01-01

**2.28.3 supply handoffs**. NPC security directs turret resupply while the gunner keeps firing. A crewmate who heard the order can relay it in person before pickup. The stock keeper leaves depleted racks at staffed battle stations to the runner. During resuscitation the original runner can redirect a life-saving item after hearing from the new caregiver. Welders can call off fuel deliveries after finishing or refuelling.

With many supply runs underway, cleanup now removes only lapsed reservations. Automated crafting yields materials reserved for delivery. Two welders can request different spare tanks, and a lost tank prompts an earlier retry.

### Changed

- Group emergency roles by patient and include timed ship threats. Distinguish parked work, forecasts and unassigned candidates.
- Require consent for the specific object used in medical salvage. Recheck the patient, inputs and time for crisis batches. Security can request compatible ammunition and long guns separately.
- Ask about an early return and withdraw at the oxygen limit. Keep track of unconfirmed returns after an escort order ends.

### Fixed

- Keep approved input pieces in recipe order when one material can fill two roles. Deliver equipment to a requester on watch.
- Verify care handoffs and follow the original condition and limb. Preserve critical care when a departure recall runs long.
- Recheck power and ammunition at manned stations, interrupted cargo moves, and separate inputs and outputs for single-item commissions on different machines.

## [2.28.2] - 2027-01-01

### Changed

- Default 2.28.2 welding and cutting profiles compare hull work. Requests show both scores. Initial pickup favours a ready tool.
- Weapon choice considers the shooter, first shot and spare ammunition. Ordinary armour no longer gets a wear estimate.

### Fixed

- Refills now check the socket, gas and percentage left, protecting installed supplies.
- Lending and equipment exchanges check observation or contact, gifts and task claims. Medics can try the next available dose.

## [2.28.1] - 2027-01-01

### Added

- Crew without a bag get first pick. Crew preparing to leave or short on space can ask to use a stocked shared pack. The Outfit setting controls requests. Declining, skipping or changing the contents leaves the transfer unapproved.
- A nearby escort can carry a spare dose for the team medic. It counts for the medic only after handoff.
- Track concurrent assignments by goal. A pending prerequisite applies to its own task. Changes in who can take a job wake the board even when the target is unchanged.
- Added crew equipment requests and a pre-departure medicine check. Approval covers one recipe batch and respects protected supplies.
- Security officers can brief the human leader on a known hostile vessel or outpost. They distinguish actual escorts from candidates, keep a watch aboard, match spare ammunition to accessible guns and use recent sightings for personal advice. The Combat tab controls the feature.

### Changed

- Medical kits keep their declared uses. Additional uses inferred from effects retain their lower priority for each condition.
- Travel estimates follow door changes. Refill jobs account for residual flow after a brownout. A single escort delivers oxygen and checks both divers before the swap. A failed Crew Initiative query retries separately for each bot and signal. Rescue assignments use current replies only.
- A return requires a crew hull. Rescue reports separate treatment, supplies and transfer. A speech impairment limits relays and a water alarm does not reveal oxygen. Interrupted cargo or ore questions can be offered again. The station distinguishes its residents from escorted passengers. Includes the 2.27.2 care and storage checks.
- In calm conditions, a caregiver without a scanner can fetch a working one before routine restocking. A flat scanner still gets a battery. A medic on standby can make one batch of a missing medicine or collect one finished item for a current patient.
- The air countdown check now compares compartment readings with the ship minimum from the same sample.

### Fixed

- Pockets can fill compatible kits in the main inventory or one level inside a bag. Item placement checks each slot. Dedicated slots no longer inflate ordinary capacity. Disabling pockets also disables direct packing.
- Corrected the emergency uses of the Enhanced Armaments NTCS patch injector. Crew prioritise effective arrest care and reassess hypoxemia after recovery.
- Count the units in each running batch, confirm medical pickup and allow replacement makers before startup. An inconclusive assessment no longer reports an unnamed shortage.
- A guard with a usable weapon can cross a dry dock without waiting for upgrades. Escorts report joining the leader once they are near and in sight. The board recognises the medic treating that patient and rechecks a delayed call for help before speaking.
- Ordered escorts stay on duty in the target outpost. Dry dock crossings no longer require a scooter or spare tank, and a failed dry crossing no longer triggers a missing-suit delay. The team report distinguishes entering from travelling.
- Water trails retain the way around rock even when the leader is close. A clear-out mission without hostages no longer triggers a rescue briefing just because of a tag. Crew injuries inside another station can be seen or reported through the usual channels.

## [2.27.1] - 2026-12-31

With Neurotrauma, a crewmate can fetch an Ambu Bag while the primary rescuer is still on the way. If the trip to a ventilator stalls,
the crew resumes care where the patient lies. Open F3 and type `cwp_board emergency` to see who is treating, who is delivering supplies
and what is holding up the rescue.

### Changed

- When an incapacitated patient stops breathing, a helper looks for an Ambu Bag with a usable oxygen or Oxygenite tank.
  Picking it up, a brief rise in the patient's oxygen or a second helper taking a different supply job no longer cancels the delivery on its own.
- After four seconds without progress on the way to a ventilator, the rescuer resumes care in place. That trip can be retried after eight seconds.
  The wait does not block surgery.
- For routine questions, a crewmate can walk over and speak before the choice panel appears if the route and situation allow it.
  The 45-second timer starts when the panel is sent. Urgent questions can go straight to the player. Chat-only clients hear the question once.
- Settings tabs stay in two rows. Long options and search text stay inside their fields. Hover over a shortened value to read the full text.
  The automatic language option names the game language once. The Advanced tab drops an outdated version note.

### Fixed

- Neurotrauma's passive stun from an open incision no longer counts as the surgeon hitting a crewmate. Damage and attacks still count.
- With the Enhanced Armaments NTCS Patch active, the Deusizine safeguard also covers the concentrated autoinjector. Bots check
  medical skill 75 and blood pressure. For hypoxemia or blood loss, they consider it from 40. The patch must own the active item.

- In Neurotrauma, rescuers stop unnecessary compressions when a patient in respiratory arrest still has a heartbeat and enough oxygen.
  CPR remains available during cardiac arrest. With severe brain damage and sufficient oxygen, a qualified rescuer can use carried mannitol
  between regular oxygen treatments if the patient is eligible.
- During surgery or a handoff, the board recognizes the crewmate actually caring for that patient.
  Scheduling surgery or fetching tools alone does not count as bedside care.
- A patient who wakes beside the surgical bed can wait there immediately. A rescuer starting unrelated work lets go so the patient can stay by the bed.
- While a powered AED or defibrillator is waiting to deliver a shock, bots hold off on another shock for that patient. A new cardiac arrest prompts immediate reassessment.
- Care reports distinguish missing or inaccessible supplies from a dose still working or a treatment that cannot be used yet.
  A missing remedy stays visible even after several other findings. The report also checks the full range for thiamine in kidney damage.
- Even without NT Gene Adaptation, CWP recognizes beneficial gene healing and treats lung inflammation from tainted genes as a chronic effect. Ordinary lung damage remains separate.

### Before you update

- Back up your save. For multiplayer choice panels, update both the server and the client to 2.27.1.
- We tested simultaneous injuries with Neurotrauma on isolated servers. The full mod set, multiplayer prompts with human players and long campaigns still need play testing.

## [2.27.0] - 2026-12-31

You can keep cargo racks clear without switching off zoned storage. The settings window helps you find the
right switch, and the emergency board shows who is treating each patient and where help is still needed.

### Added

- **Report care actions** lets the crewmate who actually treated, ventilated, started CPR, handed over supplies or moved a patient call it out. A cooldown limits repeats.
- A private **Yes / No / Skip** panel lets you decide whether to clear cargo racks, spend the last reserved dose on
  a specific passenger or break down a batch of ore. The question expires after 45 seconds. The server checks the
  situation again before acting. Your menu preferences stay unchanged. Install CWP on both client and server for the panel.
- In a round, open **ESC → CWP Settings**. Pick a category, filter with **Switches only** or turn on
  **Show descriptions** to read what each option does. Search across tabs by name, setting key or an explanation
  in your language. Cargo reminders and face-to-face reports also list the settings they need.
- **Logistics → Cargo and racks** has separate switches for diving suits, turret ammo boxes and the question at
  trading outposts. The crew keeps both kinds of gear off cargo racks by default. Suit lockers, ammunition storage
  and the rest of zoned storage still work.
- Use `!cargo status` to check free slots. At a trading outpost, `!cargo clear` lets idle crew spend up to five
  minutes moving eligible suits and ammo boxes to suitable storage. You can help. The crew asks first, leaves
  mission cargo and player belongings alone, and leaves gear in place if there is nowhere safe to put it. A
  successful clear reserves space until departure. `!cargo skip` cancels the job, reservation and reminders for
  this stop. Selecting a cargo mission can trigger one reminder.
- Open F3 and enter `cwp_board emergency`. For each emergency the board lists the lead rescuer, medicine delivery
  and transport when needed, and the time left when known. It shows who is waiting, what is blocked and why.
- **Your mods** and `cwp_mods` show how CWP handles your loaded mods. Options that require a missing mod are
  greyed out. Jobs from other mods without a profile can use the profile with the same main skill.
- Choose **Español (España)** with `!lang es` or **Español (Latinoamérica)** with `!lang latam`. Both cover crew
  dialogue, chat commands and settings. Spanish uses English for console messages with translations.

### Changed

- Emergency assignments weigh travel time, skill, likely retries and the time to hand a patient over to a medic.
  A nearby helper can still start first aid. A named medicine delivery takes precedence over a duplicate general
  supply run. Routine blood typing yields to urgent care, even on a quiet ship. Emergency blood bank checks continue.
- With Neurotrauma, the crew rechecks a sudden collapse, cardiac or respiratory arrest, stasis and key oxygen
  thresholds within the usual one-second interval. A rescuer in reach can start CPR between doses without giving
  the next dose early. Treatment refreshes that patient's assessment, including after a player gives an item.
- One rotating watch covers the ship in port and at sea. The watch can change fuel rods and help with leaks and
  fires, and takes a turret when free. A threat brings the watch back to the gun unless a life or the ship needs
  help that nobody else can give.
- An idle crewmate can walk up to you for a routine report. Alarms, calls for help and replies to your orders
  still go out immediately. The usual channel remains available when the speaker is busy or cannot reach you.
- Open a cabinet and type `!cabinet keep` to reserve it for players. The crew leaves its contents out of the
  stock count. At a Home & Harbor station the two sides keep what they need, send consumables where they are
  used and take raw materials aboard. A full station reports a lack of space.
- **Fold noise in F3** is optional and off by default. Repeated lines from the game and other mods can be folded
  when the full log is available. Errors and command replies stay visible. Check console files for account
  details before sharing them.
- The installed mod groups text files by language and leaves the test harness in the repository. Use
  `python -I tools/perf_compare.py before.log after.log --before 1 --after 1` to compare the first recorded
  performance tables from two sessions. The tool flags different ships, crew counts or time spans.

### Fixed

- Routine and directional Real Sonar pings no longer send crew to investigate an explosion. Actual explosions
  still raise alarms and crew still treat injuries from sonar.
- The treatment check and the assignment now agree on whom a bot can help. The crew avoids empty supplies and
  devices with too little charge, respects existing donor cards and recognises changes in treatment eligibility
  even when an affliction moves less than a point.
- The crew can use foam on clustered breaches again and weld small leaks from outside in calm conditions.
  A temporary threat or a moving ship can postpone a trip. The welder retries when conditions improve.
- Fuel changes can use an available rod even when another supply job is pending. Turret ammunition stocking can
  run independently of gunnery shifts and ammunition delivery. A crew change no longer strands a haul in progress.
- The final frame is counted before shutdown checks, keeping slow-frame counts and peak timing in agreement.

### Before you update

- Back up your save. For rack clearing, enable player requests, zoned storage, reshelving and work-board chores.
  A mission may need specific slots even when the free-slot count looks sufficient.
- Spanish, Japanese, Russian and Simplified Chinese still need native-speaker review. Some technical F3 output
  remains in Chinese. Use `cwp_board emergency` to inspect work in progress. The board does not issue player orders.
