// Kinds of code in the game that give another result on each screen, and that no roll of dice gives away:
// - "nearest": it picks whoever is near, or everybody in reach. With two enemies about equally near, or one at the edge, each screen picks
//   another. Homing missiles, phantoms, turrets, familiars and waves did, one after the other, each found by chance.
// - "own-save": it asks what this computer's own save has unlocked or beaten. The last boss's lamps and the crates of the hub did.
//   The same table has every place that gives an achievement, one line for each achievement ("Type::Method gives Name"): it is for good and goes to this
//   computer's player, whoever's wizard did it. Four relics in a friend's bag would have been enough.
// - "touch": what an attack does besides its damage once it has touched somebody (a handler that is given to one of the events of Attack or
//   of a wave, and what derived classes put in its place), and what the engine itself calls at a touch (OnTriggerEnter2D and the like).
//   At the edge of its reach it touches on one screen only: a trap goes off, a wheel stops, a sword breaks there and not on the others.
// - "moves": an arcana, a dash or a relic that moves its wizard by itself (or a thing: the answer says which). Between two places by the clock, a correction
//   on the way costs it steps, and it strikes elsewhere: Wind Slam did, twice.
// - "aims": an arcana that takes the aim after its beginning, or asks for a place that a wall may take away. Each screen does the first at a moment of its
//   own, and the second from a place some hundredths of a unit off. Volleys, swings, beams and held casts did, one after the other, then the great tornadoes
//   and the clouds of the meteor storm. The same for one that asks its wizard's body which way it goes or looks: the Chaos Weapons did as their time was up, and flew up to
//   28 units apart, as a body comes to rest at another moment on each screen.
//   Enemies and bosses are in it too: a method that takes the aim after the beginning of its state, asks where a wizard will be, or reads where the target
//   stands. The last stretch of the ice boss's dash did, and nothing had named it: the ice that hurts came up 4 units from where a guest saw it.
//   Helpers of a wizard are left out, as whom they aim at is in "nearest".
// - "lasting": what a touch changes in a wizard's cast and no later cast sets anew. The cast's object lives as long as its wizard, so a touch that one screen
//   missed makes all later casts differ: the leap back of a Flame Punch stayed 1.5 units longer on one screen.
// - "strikes": what hurts without a new SetAttackInfo: an attack that the game lets strike once more, one that gets its data in another way, and a class with several
//   attacks (Program.cs finds it by its fields). The recording writes a strike down as it gets its data, so the pieces of a wave were missing from it: the ice boss's
//   last ice hurt 4 units from where a guest saw it, and the comparison said nothing.
// - "late": an arcana that strikes a while after it was cast: as it lands, or at a step that its Update waits for; and one that asks as it ends whether a blow ends
//   it. The host's wizard struck and was hit in the next moment, the guest heard of the blow first, and its copy never struck: Vine Jump, twice.
// Each needs an answer in coverage/ (CodeAnswers.cs). The save's own classes are left out.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

internal static class OwnChoices
{
    private static readonly Regex Picks = new Regex(@"^(Entity::(GetClosestTarget|GetAllTargetsInRange)|(UnityEngine\.)?Physics2D::Overlap\w+)$");
    private static readonly Regex Asks = new Regex(@"^(GameDataManager::(gameData|get_GameCleared)|Item::IsUnlocked|Outfit::(unlocked|OutfitIsAvailable)|Player\+SkillState::isUnlocked)$");
    private static readonly Regex Touches = new Regex(@"^(Attack\+(Entity|Attack)CollisionEventHandler|ChaosBeamOrb\+BeamHitEventHandler|WaveCollisionDetector\+WaveCollisionEventHandler)::\.ctor$");
    private static readonly Regex ByTheEngine = new Regex(@"^[^/]+::On(Trigger|Collision)(Enter|Stay|Exit)2D$");
    private static readonly Regex Moves = new Regex(@"^((UnityEngine\.)?Rigidbody2D::(MovePosition|set_velocity|AddForce|AddRelativeForce)|Movement::(DashToTarget|MoveToMoveVector)|ThrownItem::ThrowToTargetVector)$");
    private static readonly Regex Aims = new Regex(@"^(Player(\+SkillState)?::GetInputVector|Globals::GetFailSafeLinecastVector)$");
    private static readonly Regex AsksTheBody = new Regex(@"^((UnityEngine\.)?Rigidbody2D::get_velocity|Entity::GetFacingDirectionVector)$");
    // How far a way to a wall reaches: of everything but the enemies, whose attacks go by the host's places.
    private static readonly Regex Walls = new Regex(@"^Globals::Get(Safe)?LinecastVector$");
    private static readonly Regex EnemyAims = new Regex(@"::(UpdateTargetVector|GetTracking(Vector|Position))$");
    private static readonly Regex WhereItStands = new Regex(@"^TargetInfo::(position|transform|hurtBox\w*)$");
    private static readonly Regex AsItBegins = new Regex(@"::(OnEnter|OnEnterVars|SetOnEnterVars|GetInputVector)$"); // SwingWays names the way of each cast
    private static readonly Regex Strikes = new Regex(@"^Attack::EnableForOneFrame$");
    private static readonly Regex Landing = new Regex(@"^Player\+[^+/]+::OnLanding$");
    private static readonly Regex Ending = new Regex(@"^Player\+[^+/]+::(OnExit|OnLanding)$");
    private static readonly Regex Stepping = new Regex(@"^Player\+(Use|Shoot|Summon|Throw|Tele)[^+/]+::(Update|FixedUpdate)$");
    private static readonly Regex Waits = new Regex(@"^(ChaosStopwatch::(Check(Interval)?|GetTimePercentage)|ChaosQuickStopwatch::get_(IsRunning|TimePercentage))$");
    private static readonly Regex OfTheSave = new Regex("^(GameData|GameDataManager|PlayerData)([+:]|$)");

    internal const string Gives = " gives ";

    /// <summary>The number that an instruction puts on the stack, or null.</summary>
    internal static int? NumberOf(OpCode code, int operand)
    {
        if (code == OpCodes.Ldc_I4 || code == OpCodes.Ldc_I4_S) return operand;
        int number = code.Value - OpCodes.Ldc_I4_0.Value;
        return number >= -1 && number <= 8 ? number : (int?)null;
    }

    /// <summary>The kind that a step makes its method, or null.</summary>
    internal static string? KindOf(string method, string? member) =>
        member == null ? null : Picks.IsMatch(member) ? "nearest" : Asks.IsMatch(member) && !OfTheSave.IsMatch(method) ? "own-save" : null;

    internal static IEnumerable<(string Kind, string Method)> Find(IEnumerable<TwoPlayers.Step> steps, IReadOnlyDictionary<string, List<string>>? basesOf = null,
                                                                    IReadOnlyDictionary<int, string>? achievements = null)
    {
        var found = new SortedSet<(string, string)>();
        HashSet<string> handlers = new HashSet<string>(), methods = new HashSet<string>();
        TwoPlayers.Step before = default, beforeThat = default;
        Dictionary<string, HashSet<string>> setIn = new Dictionary<string, HashSet<string>>(), readIn = new Dictionary<string, HashSet<string>>(); // field -> methods
        foreach (var step in steps)
        {
            if (methods.Add(step.Method) && ByTheEngine.IsMatch(step.Method)) found.Add(("touch", step.Method));
            if (KindOf(step.Method, step.Member) is string kind) found.Add((kind, step.Method));
            if (step.Member != null && Moves.IsMatch(step.Member) && OfAWizard(step.Method, basesOf)) found.Add(("moves", step.Method));
            if (step.Member != null && Aims.IsMatch(step.Member) && step.Method.StartsWith("Player", StringComparison.Ordinal) && !step.Method.StartsWith("PlayerMarker", StringComparison.Ordinal)
                && (step.Member.StartsWith("Globals", StringComparison.Ordinal) || !AsItBegins.IsMatch(step.Method))) found.Add(("aims", step.Method));
            if (step.Member != null && AsksTheBody.IsMatch(step.Member) && step.Method.StartsWith("Player+", StringComparison.Ordinal) && !AsItBegins.IsMatch(step.Method)) found.Add(("aims", step.Method));
            if (step.Member != null && OfAnEnemy(step.Method, basesOf) && !step.Method.EndsWith("::.ctor", StringComparison.Ordinal)
                && (step.Code == OpCodes.Ldfld && WhereItStands.IsMatch(step.Member) || EnemyAims.IsMatch(step.Member) && !AsItBegins.IsMatch(step.Method))) found.Add(("aims", step.Method));
            if (step.Member != null && (Strikes.IsMatch(step.Member) || step.Code == OpCodes.Stfld && step.Member == "Attack::atkInfo")
                && !step.Method.StartsWith("Attack:", StringComparison.Ordinal)) found.Add(("strikes", step.Method));
            if (Landing.IsMatch(step.Method) || step.Member == "FSM::get_nextStateName" && Ending.IsMatch(step.Method)
                || step.Member != null && Waits.IsMatch(step.Member) && Stepping.IsMatch(step.Method)) found.Add(("late", step.Method));
            // UnlockAchievement(which, whatever is reached): the number is loaded two steps before, or comes from elsewhere.
            if (step.Member == "AchievementManager::UnlockAchievement")
            {
                string which = beforeThat.Method != step.Method || beforeThat.Number is not int number ? "any"
                    : achievements != null && achievements.TryGetValue(number, out string? name) ? name : "number " + number;
                found.Add(("own-save", step.Method + Gives + which));
            }
            if (step.Member != null && Walls.IsMatch(step.Member) && !step.Method.StartsWith("Globals::", StringComparison.Ordinal) && !OfAnEnemy(step.Method, basesOf))
                found.Add(("aims", step.Method));
            // The handler is loaded right before the delegate is made of it.
            if (step.Member != null && step.Code == OpCodes.Newobj && Touches.IsMatch(step.Member) && (before.Code == OpCodes.Ldftn || before.Code == OpCodes.Ldvirtftn) && before.Member != null)
                handlers.Add(before.Member);
            if (step.Member != null && step.Method.StartsWith("Player+", StringComparison.Ordinal) && (step.Code == OpCodes.Stfld || step.Code == OpCodes.Ldfld))
            {
                var all = step.Code == OpCodes.Stfld ? setIn : readIn;
                if (!all.TryGetValue(step.Member, out var where)) all[step.Member] = where = new HashSet<string>();
                where.Add(step.Method);
            }
            beforeThat = before;
            before = step;
        }
        foreach (string handler in handlers) found.Add(("touch", handler));
        foreach (string field in Lasting(handlers, setIn, readIn, basesOf)) found.Add(("lasting", field));
        // The event calls what the derived class has in its place.
        if (basesOf != null)
            foreach (string method in methods)
            {
                int cut = method.IndexOf("::", StringComparison.Ordinal);
                if (basesOf.TryGetValue(method.Substring(0, cut), out var bases) && bases.Any(b => handlers.Contains(b + method.Substring(cut)))) found.Add(("touch", method));
            }
        return found;
    }

    // Set at a touch, read elsewhere, and set by no other method of the cast or of what it derives from but the constructor. Named by the cast.
    private static IEnumerable<string> Lasting(HashSet<string> handlers, Dictionary<string, HashSet<string>> setIn, Dictionary<string, HashSet<string>> readIn,
                                               IReadOnlyDictionary<string, List<string>>? basesOf)
    {
        static string TypeOf(string method) => method.Substring(0, method.IndexOf("::", StringComparison.Ordinal));
        foreach (var pair in setIn)
            foreach (string cast in pair.Value.Where(handlers.Contains).Select(TypeOf).Distinct())
            {
                bool IsItsOwn(string method) => TypeOf(method) == cast || basesOf != null && basesOf.TryGetValue(cast, out var bases) && bases.Contains(TypeOf(method));
                bool isSetAnew = pair.Value.Any(m => IsItsOwn(m) && !handlers.Contains(m) && !m.EndsWith("::.ctor", StringComparison.Ordinal));
                if (!isSetAnew && readIn.TryGetValue(pair.Key, out var reads) && reads.Any(m => IsItsOwn(m) && !handlers.Contains(m)))
                    yield return cast + pair.Key.Substring(pair.Key.IndexOf("::", StringComparison.Ordinal));
            }
    }

    // An enemy, or a state of one. BasicMinion: the helpers of a wizard.
    private static bool OfAnEnemy(string method, IReadOnlyDictionary<string, List<string>>? basesOf)
    {
        string type = method.Substring(0, method.IndexOfAny(new[] { '+', ':' }));
        if (type == "Enemy") return true;
        return type != "BasicMinion" && basesOf != null && basesOf.TryGetValue(type, out var bases) && bases.Contains("Enemy") && !bases.Contains("BasicMinion");
    }

    private static bool OfAWizard(string method, IReadOnlyDictionary<string, List<string>>? basesOf) => method.StartsWith("Player+", StringComparison.Ordinal)
        || basesOf != null && basesOf.TryGetValue(method.Substring(0, method.IndexOf("::", StringComparison.Ordinal)), out var bases) && bases.Contains("Item");
}
