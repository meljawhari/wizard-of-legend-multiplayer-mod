// Stands in for the game's DLL and for Harmony: only names and shapes count, nothing here ever runs.
using System;
using System.Reflection;

public struct Spot { public float x, y; }

public class Creature { public Creature parent; public int health; }

public class Wizard : Creature
{
    public new Wizard parent;
    public int casts, falls;
    public bool dashing, falling;
    public Spot place, aim;
    public Creature target, friend;
    public static int Count, Most;
    public static Wizard First = new Wizard();
    public void Cast(int which, bool far) { }
    public void Dash(int which, bool far) { }
    public int Hurt(Creature by) => 0;
}

public static class ChaosBundle { public static object Get(string name) => null; }

public static class Loot { public static object Prefab = ChaosBundle.Get("loot"); public static int Dropped; }

namespace HarmonyLib
{
    public static class AccessTools
    {
        public delegate ref F FieldRef<T, F>(T of);
        public delegate ref F StaticRef<F>();
        public static FieldRef<T, F> FieldRefAccess<T, F>(string name) => null;
        public static StaticRef<F> StaticFieldRefAccess<F>(Type type, string name) => null;
        public static StaticRef<F> StaticFieldRefAccess<F>(FieldInfo field) => throw new NotSupportedException();
        public static FieldInfo Field(Type type, string name) => null;
        public static MethodInfo DeclaredMethod(Type type, string name, Type[] takes = null) => null;
    }
}
