// 2.23.0: split out of RosterSweep.Errands.cs (400 lines per file). Append only: the numbers are board keys.
namespace CrewWorkPriorities
{
    /// <summary>Which feature's one-bot job an Errand lease is (WorkKey.Sub, IMPL WP4; 27 empties and 28 reactor rods are other packages'; 29 the combat loadout).</summary>
    internal enum ErrandSource
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>A turret ammo run (TurretAmmo).</summary>
        TurretAmmo = 1,
        /// <summary>The ammo keeper's job (AmmoStock).</summary>
        AmmoKeeper = 2,
        /// <summary>Making the husk cure (Husks).</summary>
        HuskCure = 3,
        /// <summary>A blood bank job (BloodBank).</summary>
        BloodBank = 4,
        /// <summary>A job for medicine (MedicalCrafting).</summary>
        Crafting = 5,
        /// <summary>Testing someone's blood type (BloodTypes).</summary>
        BloodTyping = 6,
        /// <summary>Clearing a blocked fabricator output (Fabrication).</summary>
        Clearing = 7,
        /// <summary>A storage move: reshelving, a refill, gathering (Storage).</summary>
        StorageMove = 8,
        /// <summary>Swapping a cell or a tank in gear (Recharge).</summary>
        Recharge = 9,
        /// <summary>Bringing an extinguisher to its bracket (Extinguishers).</summary>
        Extinguisher = 10,
        /// <summary>Not published any more (2.27.0; the number stays taken): the foam grenade's own errand; the board's Seal offer sends it.</summary>
        Foam = 11,
        /// <summary>The carry-back between the sub and our station (Ownership).</summary>
        CarryBack = 12,
        /// <summary>Not published any more (2.27.0; the number stays taken): the station's restock carry; the harbor's Spares jobs do it.</summary>
        Restock = 13,
        /// <summary>The upkeep round (Upkeep).</summary>
        UpkeepRound = 14,
        /// <summary>An overhaul while docked (Upkeep).</summary>
        Overhaul = 15,
        /// <summary>Refuelling a machine (Refuel).</summary>
        Refuel = 16,
        /// <summary>Welding a breach from outside (WeldReach).</summary>
        OutsideWeld = 17,
        /// <summary>A reinforcement sent out to a party (Escort).</summary>
        Sortie = 18,
        /// <summary>A teamwork job: taking over, supplies, a stretcher (Teamwork).</summary>
        Teamwork = 19,
        /// <summary>Fetching a sidearm or its ammo, or bringing one over (Sidearm).</summary>
        Sidearm = 20,
        /// <summary>Handing out a weapon from a locked cabinet in a boarding (Armory).</summary>
        Quartermaster = 21,
        /// <summary>Going to look at a clue (Investigation).</summary>
        Investigation = 22,
        /// <summary>Closing a door left open (Doorways).</summary>
        DoorPatrol = 23,
        /// <summary>A rescue outside (OutsideRescue).</summary>
        OutsideRescue = 24,
        /// <summary>Bringing air or opening a door for a crewmate (BuddyAid).</summary>
        BuddyAid = 25,
        /// <summary>The medic's ward round (Rounds).</summary>
        WardRound = 26,
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §4.1): an empties trip (Empties; was its private const 27, value unchanged).</summary>
        EmptiesTrip = 27,
        /// <summary>2.22.7 (C0, §4.1): a reactor fuel rod errand (ReactorFuel; was its private const 28, value unchanged; 2.22.8 moves it).</summary>
        ReactorRod = 28,
        /// <summary>A fighter's armour trip or its change back (CombatGear, 2.21.3).</summary>
        CombatGear = 29,
        /// <summary>2.22.2 (C0; K4): bringing something back from a cleared enemy vessel (WreckSalvage).</summary>
        WreckSalvage = 30,
        /// <summary>
        /// 2.22.2 (C0; K4): a post-battle checklist job (PostBattle). Reserved since 2.22.10 (review spec-14): no publisher
        /// uses it today; the value stays so the numbers after it never move, and 2.23's post-incident merge decides it.
        /// </summary>
        PostBattle = 31,
        /// <summary>2.22.3 (C0; K3): closing a boundary door of an emptied flooding compartment (PressureDoors).</summary>
        PressureDoor = 32,
        /// <summary>2.22.5 (C0; K2, SPEC-2.22.5 §3.3): opening again a door the crew shut for water or fire, in recovery (Recovery.PublishJobs).</summary>
        DoorRestore = 33,
        /// <summary>
        /// 2.22.6 (C0; K1, SPEC-2.22.6 §3.1 B9, D-6.24): a deferred definitive treatment with no clock, done in the next calm (a
        /// Rest BoardJob of the care plan, CarePlan; its executor is the patient's Treat path).
        /// </summary>
        CareFollowUp = 34,
        /// <summary>2.22.7 (C0, §3.7; K2): putting a loose item on the floor away (FloorSweep).</summary>
        FloorSweep = 35,
        /// <summary>2.22.7 (C0, §3.7; K2): a bot's own pockets put away (Tidy; a pinned job).</summary>
        Tidy = 36,
        /// <summary>2.22.7 (C0, §3.7; K2): handing a player what they asked to borrow (Lending).</summary>
        Lending = 37,
        /// <summary>2.22.7 (C0, §3.2; K1): the stock ledger's move at sea (StockLedger).</summary>
        StockMove = 38,
        /// <summary>2.22.7 (C0, §3.2; K1): the stock ledger's craft at sea (StockLedger).</summary>
        StockCraft = 39,
        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §3.8 P2, D-8.11; K3): a battery's charge job (PowerFeed.Batteries, Rest class, under
        /// &lt;ShipFixes powerfeed&gt;). The retired values 11, 17, 23, 28, 32, 33 keep their names and numbers.
        /// </summary>
        BatteryCharge = 40,
        /// <summary>2.22.8 (K3, D-8.35): PowerFeed's repair job on a broken link (WorkKind.Job's Sub; a BoardJob, never claimed).</summary>
        PowerRepair = 41,
        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.8, §4.2; the spec's 41 was taken by PowerRepair): the surgeon's operate job (WorkKind.Job's
        /// Sub; a BoardJob published by Surgery.Board, K2).
        /// </summary>
        Surgery = 42,
        /// <summary>2.22.9 (C0, §3.8): the closer's job after the operation (a BoardJob, K2).</summary>
        SurgeryClose = 43,
        /// <summary>2.22.10 (C0, §4.2): the departure recall — one bot sent back aboard before the sub leaves port (a BoardJob, K3).</summary>
        Recall = 44,
        NestBurn = 48, NestGuard = 49, // 2.23.0 (K3): burning out a vent nest, covering the burner (Nests; BoardJobs); 45-47: the other packages
        /// <summary>2.23.0 (K4): a pile of empties carried in a crate (a BoardJob, BulkHaul).</summary>
        BulkHaul = 50,
        /// <summary>2.23.0 (K2): going back aboard when the station cannot be held (a BoardJob, StationDefence).</summary>
        StationRetreat = 52,
        /// <summary>2.23.0 (K2): dragging the downed aboard in that withdrawal (a BoardJob, StationDefence).</summary>
        StationWounded = 53,
        /// <summary>2.25.0 (W1): loading a heavy weapon in its cabinet (a BoardJob, Armory).</summary>
        RackLoad = 54,
        /// <summary>2.25.0 (W3): going back aboard from an outpost because work waits there (OutpostHands; a BoardJob).</summary>
        BackAboard = 60,
        /// <summary>One idle speaker walking to the listener for a routine report.</summary>
        Conversation = 61,
        /// <summary>Processing one approved batch of freshly mined ore.</summary>
        OreChoice = 62,
        /// <summary>One crew member's approved batch.</summary>
        CrewMake = 63,
        /// <summary>Collect the specific piece of equipment produced by that batch.</summary>
        CrewCollect = 64,
        /// <summary>One armed responder for a threatened gun crew in a reported room.</summary>
        PostDefence = 65,
    }
}
