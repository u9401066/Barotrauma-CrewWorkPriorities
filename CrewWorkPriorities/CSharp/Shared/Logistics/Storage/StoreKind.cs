namespace CrewWorkPriorities
{
    /// <summary>
    /// What kind of stock an item is, finer than its <see cref="Zone"/>: the key of the storage plan (one main cabinet per
    /// kind and home place, <see cref="Storage.KindOf"/>). Read from what the item does, so other mods' items fit too.
    /// </summary>
    internal enum StoreKind { Medicine, MedicalDevice, Diving, ReactorFuel, Battery, Weapon, Ammo, Explosive, Tool, WeldingFuel, Material, Salvage, Food, Parts, Other }
}
