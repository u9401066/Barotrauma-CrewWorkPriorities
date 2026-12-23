// 2.26.0 (speed, no change of behaviour): the key of a table asked for every edge of a route search. Measured as LuaCs loads a mod
// (collectible, Release, .NET 8): an ask by a tuple of two objects takes 57-100 ns, by this 22-32 ns. A table by a tuple of numbers
// or by (int, WorkKey) gains nothing (19 against 12-18 ns), and one asked less than about 2,000 times a second gains less than
// 0.1 ms a second: those keep their tuples.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Two entities, in order, as one key: the same two objects (never only the same ids, vanilla uses an id again), hashed by their
    /// ids. Made from a tuple, so a table's callers stay as they are.
    /// </summary>
    internal readonly struct EntityPair : IEquatable<EntityPair>
    {
        /// <summary>The two entities (null allowed).</summary>
        public readonly Entity First, Second;

        /// <summary>The key of the two.</summary>
        public EntityPair(Entity first, Entity second)
        {
            First = first;
            Second = second;
        }

        /// <summary>The key of a tuple.</summary>
        public static implicit operator EntityPair((Entity First, Entity Second) pair) => new EntityPair(pair.First, pair.Second);

        /// <summary>The same two objects in the same order.</summary>
        public bool Equals(EntityPair other) => First == other.First && Second == other.Second;

        /// <summary><see cref="Equals(EntityPair)"/> for a boxed key.</summary>
        public override bool Equals(object obj) => obj is EntityPair other && Equals(other);

        /// <summary>A hash of the two ids (an entity's id doesn't change).</summary>
        public override int GetHashCode() => (First?.ID ?? 0) * 65599 ^ (Second?.ID ?? 0);
    }
}
