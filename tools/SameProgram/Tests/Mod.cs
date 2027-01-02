// One small mod, written three times: with lookups by name (BEFORE), directly (AFTER), and directly with one fault in each method (WRONG).
#nullable disable
using System;
using System.Reflection;
using HarmonyLib;

public static class Mod
{
    private static FieldInfo Named(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
#if BEFORE
    private static readonly AccessTools.FieldRef<Wizard, int> Casts = AccessTools.FieldRefAccess<Wizard, int>("casts");
    private static readonly AccessTools.FieldRef<Wizard, bool> Dashing = AccessTools.FieldRefAccess<Wizard, bool>("dashing");
    private static readonly AccessTools.FieldRef<Wizard, Spot> Place = AccessTools.FieldRefAccess<Wizard, Spot>("place");
    private static readonly AccessTools.FieldRef<Wizard, Creature> Target = AccessTools.FieldRefAccess<Wizard, Creature>("target");
    private static readonly AccessTools.StaticRef<int> Count = AccessTools.StaticFieldRefAccess<int>(typeof(Wizard), "Count");
    private static readonly AccessTools.StaticRef<int> Dropped = AccessTools.StaticFieldRefAccess<int>(typeof(Loot), "Dropped");
    private static readonly FieldInfo Falls = AccessTools.Field(typeof(Wizard), "falls");
    private static readonly FieldInfo Parent = AccessTools.Field(typeof(Wizard), "parent");
    private static readonly MethodInfo Cast = AccessTools.DeclaredMethod(typeof(Wizard), "Cast");
    private static readonly MethodInfo Hurt = AccessTools.DeclaredMethod(typeof(Wizard), "Hurt", new[] { typeof(Creature) });

    private static FieldInfo Late;
    private static AccessTools.StaticRef<int> Lazy;
    public static void Fills() => Late = Named(typeof(Wizard), "falls");

    public static int ByHelper(Wizard w) => (int)Named(typeof(Wizard), "casts").GetValue(w);
    public static int FilledLater(Wizard w) => (int)Late.GetValue(w);
    public static int OfALookup() { Lazy = AccessTools.StaticFieldRefAccess<int>(AccessTools.Field(typeof(Wizard), "Count")); return Lazy(); }
    public static int Kept(Wizard w) { int had = Casts(w); Casts(w) = 5; return had; }
    public static bool Reads(Wizard w) => Dashing(w) && Casts(w) > 2;
    public static void Writes(Wizard w, int n) => Casts(w) = n;
    public static void Adds(Wizard w) => Casts(w) += 1;
    public static float PartOfStructure(Wizard w) => Place(w).x;
    public static void WritesPart(Wizard w) => Place(w).y = 3f;
    public static void Order(Wizard w) { Casts(w) = 1; Dashing(w) = true; }
    public static int ByFieldInfo(Wizard w) => (int)Falls.GetValue(w);
    public static void SetByFieldInfo(Wizard w) => Falls.SetValue(w, 7);
    public static Wizard Hides(Wizard w) => (Wizard)Parent.GetValue(w);
    public static void Calls(Wizard w) => Cast.Invoke(w, new object[] { 3, true });
    public static int CallsAndGives(Wizard w, Creature by) => (int)Hurt.Invoke(w, new object[] { by });
    public static Creature Either(Wizard w) => Dashing(w) ? Target(w) : null;
    public static Func<Wizard, bool> Lambda(int n) => w => Casts(w) == n;
    public static void Static() => Count() = 4;
    public static void Later() => Dropped() = 0;
    public static void Init() => Dropped() = 1;
#elif AFTER
    public static void Fills() { }
    public static int ByHelper(Wizard w) => w.casts;
    public static int FilledLater(Wizard w) => w.falls;
    public static int OfALookup() { return Wizard.Count; }
    public static int Kept(Wizard w) { int had = w.casts; w.casts = 5; return had; }
    public static bool Reads(Wizard w) => w.dashing && w.casts > 2;
    public static void Writes(Wizard w, int n) => w.casts = n;
    public static void Adds(Wizard w) => w.casts += 1;
    public static float PartOfStructure(Wizard w) => w.place.x;
    public static void WritesPart(Wizard w) => w.place.y = 3f;
    public static void Order(Wizard w) { w.casts = 1; w.dashing = true; }
    public static int ByFieldInfo(Wizard w) => w.falls;
    public static void SetByFieldInfo(Wizard w) => w.falls = 7;
    public static Wizard Hides(Wizard w) => w.parent;
    public static void Calls(Wizard w) => w.Cast(3, true);
    public static int CallsAndGives(Wizard w, Creature by) => w.Hurt(by);
    public static Creature Either(Wizard w) => w.dashing ? w.target : null;
    public static Func<Wizard, bool> Lambda(int n) => w => w.casts == n;
    public static void Static() => Wizard.Count = 4;
    public static void Later() => Loot.Dropped = 0;
    public static void Init() { }
#else
    public static void Fills() { }
    public static int ByHelper(Wizard w) => w.falls;
    public static int FilledLater(Wizard w) => w.casts;
    public static int OfALookup() { return Wizard.Most; }
    public static int Kept(Wizard w) { w.casts = 5; int had = w.casts; return had; }
    public static bool Reads(Wizard w) => w.dashing || w.casts > 2;
    public static void Writes(Wizard w, int n) => w.falls = n;
    public static void Adds(Wizard w) => w.casts -= 1;
    public static float PartOfStructure(Wizard w) => w.place.y;
    public static void WritesPart(Wizard w) => w.aim.y = 3f;
    public static void Order(Wizard w) { w.dashing = true; w.casts = 1; }
    public static int ByFieldInfo(Wizard w) => w.casts;
    public static void SetByFieldInfo(Wizard w) => w.falls = 8;
    public static Wizard Hides(Wizard w) => (Wizard)((Creature)w).parent;
    public static void Calls(Wizard w) => w.Dash(3, true);
    public static int CallsAndGives(Wizard w, Creature by) => w.Hurt(w);
    public static Creature Either(Wizard w) => w.dashing ? null : w.target;
    public static Func<Wizard, bool> Lambda(int n) => w => w.casts != n;
    public static void Static() => Wizard.Most = 4;
    public static void Later() => Loot.Dropped = 2;
    public static void Init() => Loot.Dropped = 1;
#endif
    public static int Untouched(int a) => a * 2;
}
