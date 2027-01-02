# How the mod is tested

**In short:**

- Most testing is done by programs: over 2,600 checks without the game, and over 600 tests in which copies of the real game play by themselves.
- Most of these tests are played at two speeds, 60 and 120 pictures a second, which makes over 1,200 runs in a full round.
- While they play, each copy writes down what its player sees and hears. In over 500 of these tests a program compares the screens afterwards, and a difference makes the
  test fail, even if nothing else went wrong.
- Every arcana, relic and outfit, every enemy and every room has its turn, and hard moments are staged on purpose: a blow in the middle of a cast, a connection that
  breaks as somebody dies.
- It is still a playtest version. Some tests fail, faults are known, and few people have played it so far. What is not tested stands [below](#what-is-not-tested-or-not-finished).

The numbers on this page are counted from the tests themselves, and a check fails if one of them is too high. They say how much there is, not how much of it passes: that
stands on the page of each version, under [Releases](../../../releases).

## What is tested

**Without the game.** Over 2,600 checks without the game try the mod's rules one by one, for example what happens if a message comes late, twice or never. Over 1,300
checks of the program that compares the screens make sure that it finds what it should.

**With the real game.** A test starts one or more copies of Wizard of Legend with the mod. They connect, play by themselves and say what came out. Nobody presses a
button.

- Over 450 tests play with two copies, over 100 with three and over 25 with four. A few need only one, for example for a menu.
- Most are co-op. Over 180 tests are about versus.
- They go through joining, leaving and coming back, the tutorial, the hub, floors, bosses, shops, chests, menus, the ending, and whole versus matches.

**One after the other**, so that nothing is forgotten:

- every arcana, normal, empowered and, if it can be one, as the signature, cast by the host and by a guest, in co-op and in versus;
- every relic, once with each wizard, in co-op and in the duel after a boss;
- every outfit;
- every enemy that the game uses, with each of its attacks;
- every room of the game's five areas.

**Whole runs.** Three copies play from the hub to the credits. There are eight such runs, which begin in different areas or have other rules.

## How we test

### The screens are compared

Every copy of the game keeps a diary: where everybody stands, health, damage numbers, which picture of a movement is shown, effects, shots, sounds, music, gold, what
lies on the floor. Afterwards a program lays the diaries side by side. A guest hears of everything a little later than the host, so small delays are allowed, each
kind within its own limit. Whatever is beyond its limit makes the test fail.

Some tests are not compared this way. They make the screens differ on purpose, never leave the title screen, or have only one player. They check the result itself.

### Two speeds: 60 and 120 pictures a second

At 60, each picture stands twice as long as at 120, so more things fall into the same picture and can happen in another order. Some faults show only at one of the two.
Counted at each of its speeds, that is over 1,200 runs in a full round.

Only one speed have the tests that measure how the game feels, those that need a speed of their own, and the very long ones: whole runs, and half an hour of play
without a break.

There are also tests in which the players' computers differ: 144 pictures a second for one and 60 or 30 for the other, and 120 against a very slow 15.

### Tables of what meets what

Many faults of an online game appear only when two things happen at the same moment. So we keep tables of what can meet what, and play them row by row.

**A cast, and what comes in between.** The game's arcana, over 180 arcana in all, are sorted into ten kinds that work alike: swings, shots, volleys, held ones, dashes,
leaps, arcana in several steps, buffs, helpers, and those that hold somebody. These kinds are crossed with what can happen during a cast: a blow, ice, poison, death, a
fall, a grab, a shove, an opened menu, a game that stands still, a lost connection, and more. It happens as the button is pressed, as the cast begins, as its work
comes out, or shortly after. That makes over 190 moments in co-op and over 30 in versus. Sometimes the host casts, sometimes a guest. Each round can draw other arcana
of the same kind. A small part of the table:

| The cast | a blow | ice | death | a fall into a pit | a grab |
|---|---|---|---|---|---|
| a shot | played | played | played | played | played |
| a dash | played | played | played | played | played |
| a leap | played | played | played | - | played |
| a helper | played | played | played | - | - |

**Relics and arcana.** Of the game's over 300 relics, many only do something with one kind of arcana, for example with dashes. A list read from the game has over 100
pairs of a relic and a kind of arcana, and each names the test that plays the two together.

**Connections.** Over 40 tests play over a slow or bad line, made by a program between the copies. The largest group plays a session over each of these lines, in
co-op and in versus, as far as the moment exists there:

| The line | What it does |
|---|---|
| slow | every answer takes 0.1 or 0.2 seconds longer |
| uneven | some messages take longer than others, by up to 0.05 seconds |
| lossy | one message in twenty is lost |
| narrow | little fits through at once |
| broken | nothing comes through for 2 to 8 seconds, just as a floor loads, somebody buys something or dies, a boss fight begins or a versus round ends |

**What the tables leave out.** Not everything is crossed with everything; that would never end. If many things work in the same way, a few stand for all of them. Pairs
that cannot affect each other are left out. The reasons are written down: [pairs left out](../coverage/left-out.tsv) and [other things that meet](../coverage/crossings.tsv).

### Random players

In some tests three wizards do things at random: cast, dash, walk, open the pause menu, while blows, ice and falls come in between. Each has a random outfit, arcana and,
in co-op, relics. A number decides what they all do. With the same number the same list is played again, so a fault can be looked for again.

### When a fault is found

1. The cause is looked for in the recordings, before anything is changed.
2. The repair gets a test that fails without it and passes with it.
3. Then we look for the same kind of fault everywhere else it could be.
4. If possible, a check is added that stops this kind from coming back.

### Lists that ask for an answer

Over 60 lists in this project say what there is and how it is dealt with online: what rolls dice, what makes a sound, what waits for the host. Many are compared with the
game's own code. If that has something without an answer in the list, a check fails. Other lists are written by hand, and what nobody thought of is missing there.

## What is not tested, or not finished

- **Some tests fail.** The page of each version says how many, and names the known faults: [Releases](../../../releases).
- **Long runs are rare.** Whole runs and half an hour of play without a break take long, so they are not repeated for each version.
- **Linux, Steam Deck and macOS** have never been tried. All tests run on Windows.
- **All copies play on one computer.** The bad lines are made by a program. They are not the real internet.
- **Steam invites** are mostly tested with a stand-in for Steam. Only a little has been tried with the real one.
- **Few real people** have played it so far. They do things that no program thinks of.
- **Whether it feels good** only a person can say. Programs measure delays and jerks, not fun.

## For developers

[coverage/README.md](../coverage/README.md) names all lists and what guards them. [BUILDING.md](BUILDING.md) says how to run the tests.
