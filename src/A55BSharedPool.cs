// The rule by which two aircraft types share one stock (A55BSupply.cs applies it to the game). No game or Unity types, so tfr-sim tests
// this same file (SupplyTest.cs). The game keeps a count for each type; after every Step both counts are the pool's.
using System;

namespace A55BEvictor
{
    internal interface IStock
    {
        bool Has(int type);                 // the type has an entry (0: ours, 1: theirs)
        int Count(int type);
        void Modify(int type, int change);  // only the count
        bool Wanted(int type);              // a player is waiting in line for this type
        void Deliver(int type);             // one arrives as from a factory: a waiting player gets it, otherwise the count goes up
    }

    internal sealed class A55BSharedPool
    {
        int last; bool shared, unsettled;     // unsettled: the game threw while the counts were being set, so one may still be the old one

        internal void Step(IStock stock)
        {
            if (unsettled && stock.Has(1)) Put(stock, last);
            unsettled = false;
            int ours = stock.Count(0), theirs = stock.Count(1);
            // not shared yet, or the lists have been emptied since (a mission loaded again): start from what the mission gives both
            if (!shared || !stock.Has(0) || !stock.Has(1))
            {
                // shared from when there are any of theirs: a mission that stocks only ours does not start handing out theirs
                if (!stock.Has(1)) { shared = false; return; }
                last = Math.Max(0, ours) + Math.Max(0, theirs) - Hand(stock, 0, theirs); shared = true;
                Put(stock, last); return;
            }
            if (ours == last && theirs == last) return;
            int gainedOurs = ours - last, gainedTheirs = theirs - last, pool = last + gainedOurs + gainedTheirs;
            // one more of either type also serves a player waiting for the other
            pool -= Hand(stock, 1, gainedOurs) + Hand(stock, 0, gainedTheirs);
            last = Math.Max(0, pool); Put(stock, last);
        }

        static int Hand(IStock stock, int type, int arrived)
        {
            int given = 0;
            for (int i = 0; i < arrived && stock.Wanted(type); i++)
            {
                int before = stock.Count(type); stock.Deliver(type);
                if (stock.Count(type) == before) given++;
            }
            return given;
        }

        void Put(IStock stock, int pool)
        {
            unsettled = true;
            for (int type = 0; type < 2; type++) { int change = pool - stock.Count(type); if (change != 0 || !stock.Has(type)) stock.Modify(type, change); }
            unsettled = false;
        }
    }
}
