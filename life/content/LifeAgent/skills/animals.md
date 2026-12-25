---
name: animals
description: "Animals in the town: what a kind of animal is like (life.species), animals with a name and herds (life.animal, life.herd), where they live and who keeps them, and a kind's own way of deciding (decides)."
---
# Animals

Animals live in the town as the people do, without being asked anything: each goes by what its kind is like (what it eats, what it fears, when it is about) from one thing to the next. You write which there are, whose they are, where they live; the program knows the common ones.

```lua
life.place{ id = "stable", name = "马棚", kind = "stable", building = "马棚", shelter = true }
life.place{ id = "pasture", name = "北坡", kind = "pasture", at = at(40, -90) }
life.species{ id = "sheep", who = "hill sheep: thick grey fleece, black faces", dress = { coat = {.62,.6,.55}, mark = {.1,.1,.1} }, gives = { wool = { every = 28, much = 3 }, mutton = 10 } }
life.animal{ id = "horse.zhou", species = "horse", name = "栗子", who = "a stout old chestnut, white blaze", dress = { coat = {.36,.19,.1}, mane = {.2,.1,.06} }, owner = "zhou", home = "stable" }
life.animal{ id = "dog.zhao", species = "dog", name = "灰灰", owner = "zhao", home = "h.zhao", follows = "zhao" }
life.herd{ id = "flock", species = "sheep", count = 12, owner = "liu", home = "pen", range = "pasture" }
life.animal{ id = "cat.quay", species = "cat", at = at(30, 57) }        -- nobody's
```

- The common ones, ready as they are: horse, donkey, camel, cow, sheep, goat, pig, dog, cat, hen, duck, gull, crow, owl, hawk, cod, rabbit, rat, deer, wolf. Write life.species only for what is different here, or for a kind there is none of (`like` = the one it starts from).
- `who` is how it looks, in one sentence; `dress` is what it is drawn in: coat, mark (face, belly, legs) and mane, each {r, g, b} from 0 to 1. The species' for all of them, each a little lighter or darker; an animal's own for that one alone.
- `home` is a place: a stable, a pen, or simply its owner's home. `range`: where it grazes by day. `follows`: whom it goes about with. A pen or a pasture needs to be where one can walk to.
- The owner (or someone of their household) feeds them once a day out of what they have (stock, larder), as part of their day, and takes what they give; you need not write it into the habit. With `doing = "herd"` at the pasture in a habit, the flock goes with them; without, it goes out and home by itself.
- What they eat and give are goods when life.goods has them (egg, milk, wool, hay): then they are counted, eaten, sold. What is no goods here (grass, scraps, hay nobody trades) costs nothing. Give what they give a food goods or a price, or it comes to nothing.
- A few go a long way: a horse or two, some dogs and cats, hens by a few houses, one flock. Dozens of one kind for the many; hundreds are too many.
- They can starve, stray, be stolen from, burn, be eaten. Their owner feels it.

## What a kind is like

`life.species{ id, name, who, like, plan, eats, fears, active, ... }`; only what you say changes.

- `plan`: quadruped, bird, fish. `height`: at the shoulder, metres; bigger is stronger. `strength`: a grown man is 1 (a cat .05, a dog .35, a wolf .8, a horse 3).
- `eats`: a list of grass, scraps, goods by id, other species by id, person. `a_day`: portions. `lasts`: days it lives with nothing. `fears`: species by id, person, fire, storm, engine.
- `active`: day, night, any. `herd`, `tame`, `flies`, `pulls` (a cart): true or false. `carries`: riders. `walk`, `run`: metres a second. `gait`: how it walks when not as its build does (amble, pace, trot, hop).
- `sees`, `smells`, `loud`: metres. `call`: what one hears. `young`: a year each. `gives = { egg = { every = 2, much = 1 }, meat = 12 }`: every so many days; a number alone, once, when slaughtered.
- No common kind eats people. One that is told to (eats = { "person" }) tries when it is hungry: a house cat only scratches and gets kicked, one as big as a tiger, or a pack, kills at night. People are hurt, die, keep in after dark, go after the beast.

## A kind's own way of deciding

Where the table does not say it, `decides`: a piece of Lua, run for each of that kind every time it chooses what to do next. The program has already made a list of what the table would have it do, each with a score (about .4 idle, .8 a habit, 1 to 1.5 pressing); your code only adds to it, changes scores and takes things off; then the best is done. Write only what is particular to this kind.

```lua
life.species{ id = "crow", decides = [[
  if me.mouth ~= "" then want{ doing = "bring", to = me.home, score = 2 } return end
  for _, t in ipairs(see.goods{ shiny = true, within = 60, unwatched = true }) do
    want{ doing = "take", what = t, score = .9 + .5 * me.bold }
  end
  drop("flee", "fire")          -- not afraid of fire
]] }
```

- `me`: id, name, species, at, place, home, owner, herd, doing, hungry, thirsty, tired, afraid, hurt (0 to 1 or so), mouth (the goods in it), hoard, lost, bold (0 to 1, this one's own), hour, day, and `me.keep`, a small table of its own that lasts.
- `see.people{ within, asleep, alone, outdoors }`, `see.animals{ within, species, lost, herd }`, `see.goods{ within, id, shiny, food, unwatched }`, `see.places{ within, kind }`, `see.fires{}`, `see.weather{}`: lists, nearest first, of what its eyes, nose and ears reach. Goods are shiny when life.goods says `shiny = true`.
- `options`: the list (doing, what, kind, score). `want{ doing, what, to, score, minutes, run }`, `score(doing, value, what)`, `drop(doing, what)`.
- What an animal can do: go (to), about (wander near), follow, flee, eat (grass, scraps, trough, goods, or a living thing: it goes for it), drink, rest, sleep, call, attack, take, bring (to a place, or someone: set down before them), herd (what = a herd, to = a place), guard (what = a place or someone), nuzzle. Nothing else: no opening doors, no talking.
- It has only so many steps a run. One that fails is stopped for that kind, which then lives by the table; look at the log for the line saying so.
