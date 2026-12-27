---
name: life
description: "The life code: places and spots, kinds and people (their words, home, work, nature, money), their ordinary day, and what is sown between them (bonds, debts, what is said, plans); asking the scene and the town."
---
# The life code

life.lua is the town: the places people go, the people and their days, and what is between them at the start. The game runs it once and lives the town from four in the morning of the first day; what happens after is the game's (the town skill).

Points are those of world.js: x and z in metres. Never write a point as three numbers of your own: `at(x, z)` is a point of world.js on the ground there (with floors one above another, give the height as the third: at(x, z, 3.2)), `built(name).at` is before that building's door, `thing(...)` is something inside. A direction ("face") is `turned(degrees)` of world.js (0 looks to +z, 90 to +x), or the .face of a thing. In the game a point drops to the nearest floor one can stand on.

## Asking the place

```lua
print(scene.read("world.js"))                               -- the whole of it: buildings, streets, water, the folk set about it
for _, n in ipairs(built()) do                              -- every named building
  local b, l = built(n), {}
  for kind, list in pairs(b.has) do l[#l + 1] = kind .. " " .. #list end
  print(n, "door", b.door, "rooms", table.concat(b.rooms, "/"), table.concat(l, ", "))
end
local c = thing("老锚酒馆", "counter")                       -- the first counter there: c.at where its keeper stands, c.face, c.room
local s = thing("鱼市", "stall", 2)                          -- the second stall
local h = thing("老锚酒馆", "hearth", 1, "厨房")              -- the first hearth of its kitchen
print(scene.ground(5, 12))                                  -- the height of the floor there and whose room it is ("" out of doors); nil: nobody can stand there
```

The kinds of things: counter, stall, table, seat, bed, shelf, store, desk, hearth, oven, forge, anvil, loom, altar, well, boat, mooring, and whatever world.js names itself with use(). What a building lacks nobody can do there: a house with no bed is no home for a family.

## Places and spots

```lua
life.place{ id = "bakery", name = "面包房", kind = "bakery", at = built("面包房").at, inside = true, building = "面包房", open = {6, 14}, keeper = "zhou" }
local c = thing("面包房", "counter")
life.spot{ id = "bakery.counter", place = "bakery", at = c.at, face = c.face }
life.place{ id = "h.zhou", name = "周家", kind = "home", at = built("周家").at, inside = true, building = "周家" }
life.place{ id = "square", name = "空场", kind = "square", at = at(-3, 8) }
```

- place: where people go. at is where one arrives (before the door, the middle of a square). inside = true: arriving is going in (homes, shops one enters); building is the building's name in world.js, exactly: give it with every place gone into, and they find their own way to its door, its seats, beds, counters and tables. open is its hours (from, to; past midnight is fine: {17, 2}); keeper is the person who runs it (they open it; they sell there). kind is one the game knows: home, tavern, bakery, food (one can eat there), square, market, quay (places with people, where the lonely go), church, shop, yard (a workplace out of doors), view (where the curious wander), work (a workplace).
- shelter = true: a roof over a place not gone into (a gallery, a market hall, a shed). Rain keeps people off open places (not from work there); a storm keeps them home, work out of doors too. A place with a building is a roof as it is: in the wet the people at it go in (the tables out front of a tavern), and come out when it clears. A square, a quay, a yard has neither.
- spot: one person's place to stand in a place (a counter, a stall, a place at the rail). One spot holds one person at a time; a place with no free spot has people stand about its point. Where a counter, a stall, an anvil or an oven stands, put the spot of whoever works there on it (thing(...).at and .face).
- Free land: `life.plot{ id = "plot.east", name = "东头空地", at = at(20, -34), size = {8, 6} }` (w, d in metres). Someone with the money for the stuff may build a house of their own there, one house to a plot; when it is done they move in and it can be walked into; it burns like any house. Pick level ground with nothing standing on it and a metre free all round (look at the map, try it with the builder's plan); two or three on the edge of a town are plenty.
- Ids are short (letters, digits, _ . -); places and spots share them. "home" and "work" are taken (a habit's own home and work).

## Kinds and people

```lua
life.town{ about = "a walled harbour town of the Middle Ages, in the north: stone and timber houses, a church, a guild hall" }
life.weather{ clear = .35, cloudy = .35, rain = .25, storm = .05, lasts = 9 }

life.kind{ id = "fisher", name = "fishermen", who = "fishermen of a harbour town: sunburnt, rough short jackets, trousers rolled up, caps, young and old",
  dress = { top = { {.30,.34,.38}, {.38,.30,.22}, {.26,.30,.26} }, leg = "drab", hat = { "cap", "scarf" }, hair = { {.2,.13,.08}, {.5,.36,.2} } },
  voice = "loud and blunt, the weather and the catch in every other sentence", wants = "a safe trip out and full nets", never = "say an unlucky word on a boat" }

local zhou = life.person{ id = "zhou", name = "Old Zhou",
  who = "a stout baker of fifty, flour on his apron, round face, eyes that narrow when he smiles",
  dress = { top = {.6,.57,.5}, apron = "linen", leg = "drab", hat = "cap", wide = 1.15, hair = {.5,.4,.3} },
  home = "h.zhou", work = "bakery", money = 30, wage = 1.2, cost = .4,
  nature = { warm = .8, proud = .6, talkative = .7, tact = .7 },
  about = "the baker, the shop his father's before him, up before dawn to knead the dough",
  voice = "slow and polite, likes to put things in terms of dough and ovens", wants = "to hand the shop on in good order",
  never = "shame an old neighbour in front of people" }

for i, h in ipairs({ "h.f1", "h.f2", "h.f3" }) do
  life.person{ id = "fisher" .. i, name = ({ "A-Hai", "Big Liu", "Old Sun" })[i], kind = "fisher", home = h, work = "pier3",
    nature = { social = .4 + .2 * i } }
end
```

- life.weather: how much of the time the sky is clear, cloudy, rain or storm (shares, 0 to 1), and about how many hours a sky lasts before it may turn (lasts, 8 if not given); spells fix a sky for some hours of a day (spells = { { day = 3, from = 6, to = 20, sky = "storm" } }). A town with seasons may give a season its own shares (autumn = { clear = .3, cloudy = .3, rain = .25, storm = .15 }); in winter rain and storms fall as snow. Write it once, for the land world.js shows: rain and storms by a northern sea, little rain in a desert. Without it the sky is always clear. The weather is the game's after that: you do not write what people do in the rain.
- life.calendar: the town's week, `life.calendar{ week = 7, rest = 7 }` (how many days, which of them nobody works), and its seasons if it has them: `season = 7` days a season (or each its own: `season = { each = 7, winter = 20 }`), `starts = "summer"` the first day's (spring, summer, autumn, winter). The light and winter's snow follow the season; you do not write them. On the day of rest the game has people stay home instead of working, go to a church the town has in the morning, and keep only the places that feed people (a tavern, a bakery) open; you do not write a second habit for it. Without it every day is a working day.
- life.town: where and when the place is and what its people live on, in a sentence, as world.js shows it. Whoever speaks as one of them goes by it. Write it once, before the people.
- who: one plain sentence of who they are to look at (age, build, manner).
- dress: what they are drawn in. Leave it out for a person who has the name of a figure in world.js: they keep those clothes. Else a table, only what is to be said of it:
  - top, arm, leg: a colour {r, g, b} (0 to 1; cloth is rarely brighter than .5) or the name of a stuff: linen, white, drab, olive, habit, black, blue, red, wine, leather, straw, grey, mail, steel, gold. arm is as top when left out.
  - skirt: "coat" (to the thigh, trousers under it), "gown" (to the ground), "robe" (to the ground, wide sleeves). cape, cloak, apron, belt: a colour or a stuff.
  - hat: "cap", "brim", "straw", "scarf", "cone", with hatColor; or hood: a colour. helm = 1, plate = 1: a helmet, armour. hair: a colour (long = 1, bun = 1); beard: a colour.
  - tall: 1 as usual, .58 a small child, .7 a child of nine, .88 a half-grown one; wide: likewise.
  - hold: "staff", "rod", "lantern", "basket", "broom", "crate", "spear"; bag = 1; sword = 1; shield: a colour.
  - in a life.kind any of these may be a list of several ({ "cap", "scarf" }, { {..}, {..} }): each of the kind takes one.
- kind: one of a life.kind. The kind's dress is that of all its people; each person of it is the next one of the kind. Give either who or kind.
- home and work are places; a person with neither stands where at puts them (at(x, z), face) and lives no day.
- money is coins at the start (20 if not given); wage is what an hour of work brings in, cost what it costs (flour, iron); anyone with work and neither earns .6 an hour.
- about, voice, wants, never: who they are (their trade, their age, their lot), how they talk, what they want, what they would never do; a sentence each, in the town's language. Whoever speaks as them goes by these (the player may talk to anyone freely): write them for everyone of their own and for each kind (a kind's voice, wants and never are those of its people; its who says who they are). Only what stays true: not a debt, a quarrel or a plan, which the game keeps itself.
- nature: numbers from 0 to 1 (.5 when not given). The game reads social (likes company), curious (wanders), diligent (keeps to the clock), warm (soft, forgiving), proud (minds their face), tact (will not shame someone in front of others), temper, talkative (passes things on), honest (keeps their hands off what is not theirs, owns up; when not given, worked out from the others and by chance: people steal, cheat, tell on each other and pay each other back by rules, so a few well below .3 and what they hold against whom make a town with stories). Others are kept, not read.
- life.person returns the id.

## The ordinary day

```lua
life.habit(zhou, {
  { from = "4:30", at = "work",           doing = "work" },
  { from = 7,      at = "bakery.counter", doing = "work" },
  { from = 12,     at = "home",           doing = "eat" },
  { from = 13,     at = "bakery.counter", doing = "work" },
  { from = 19,     at = "tavern",         doing = "drink" },
  { from = "21:30", at = "home",          doing = "sleep" },
})
```

Steps go in the order of the day, each from an hour (5.5 or "5:30") until the next; the last runs into the first. at is a place, a spot, "home" or "work". doing is one the game knows: work, rest, eat, drink, sleep, chat, walk, pray, shop (others are kept as words). Give breakfast: a day that starts with work and no meal makes them hungry by mid-morning. One habit per person.

## What is sown

```lua
life.bond("zhou", "tie", .45, "neighbours for twenty years")          -- both ways
life.bond("wu", "lin", -.3, "an old quarrel over a net", .1)            -- the fifth: how the second stands with the first
life.owes("tie", "zhou", 28, "three months of bread")
life.knows("wu", { about = "lin", text = "Lin waters down the tar she sells.", bad = true })
life.plan("zhou", { kind = "collect", who = "tie", why = "the shop is short too" })
life.plan("ah", { kind = "makeup", who = "zhou", other = "tie", why = "fond of both" })
life.plan("shi", { kind = "talk", who = "tie", why = "four years an apprentice: when can he set up on his own" })
```

- bond: how close two people are, -1 (enemies) to 1, and why.
- owes: a debt, in coins, and what for.
- knows: something someone says of someone, as one would say it; bad when it does them no credit (it can reach them, and they will want to know who said it).
- plan: something someone means to do: collect (a debt from who), avoid (who), apologise (to who), makeup (go to who on behalf of other), talk (go and talk to who about something: why says what about, in a sentence of theirs; what is said and how it ends is theirs, when the game has the residents' minds on, else by who they are and how they stand).
- All of them name people written before them.

## Trade (goods, making, selling, the ship)

```lua
life.goods{ id = "fish", name = "fish", price = 2, food = true, keeps = 3 }   -- food: a meal; goes off after 3 days
life.goods{ id = "flour", name = "flour", price = .5, size = "load", per = 40, pack = "sack", made = "cloth", wet = "ruins" }
life.make{ kind = "fisher", makes = "fish", per_hour = .9, rain = .6 }    -- working makes it; a storm: none
life.make{ who = "zhou", makes = "bread", per_hour = 4, uses = { flour = 1 } }
life.trade{ who = "zhou", sells = { "bread" }, keep = { bread = 30, flour = 130 } }   -- sells at their work
life.ship{ at = "quay", every = 3, from = 9, to = 15, sells = { flour = .5 }, buys = { fish = 2 } }
life.larder("h.zhou", { bread = 2 })
life.town{ about = "...", upkeep = 1 }                                     -- what a day's living costs each
```

- Without life.goods the town has no goods and nobody goes hungry for want of them. With it, people eat what there is: the larder at home, what a seller has; a sold-out seller feeds nobody, prices rise as stock falls.
- Whoever makes or trades earns by selling, not by a wage; a wage at the ship's place is paid only while the ship is in; a wage in someone else's shop comes out of the keeper's purse. Those who share a home share a purse.
- Goods have a place in the world (all of it optional; leave it out and the goods are where they are bought at once):
  - size: what one is carried in (handful, hand, armful, load, cask), per: how many of it that holds, pack: the word for one (default by size). What comes off the ship with a size is put down where the ship ties up, the buyer's, and carried in a trip at a time to where the buyer sells: by whoever works there and neither makes nor trades (dockers, for the owner's pay by the time a trip takes), else by the owner. A ship's cargo of flour takes a morning to carry in; write a few dockers where the ship ties up.
  - keeps: how many days it keeps (longer in the cold); the oldest is sold and eaten first, what goes off tonight sells cheaper, a seller does not buy more of it while some of theirs goes off.
  - wet = "ruins": left out in the rain where nothing is over it, it is ruined. made: what it is made of (wood, cloth, ...).
- Things with a name (optional): `life.thing{ id = "boat.hai", kind = "boat", name = "阿海的船", owner = "hai", at = "pier3", users = { "he" } }` (kind: boat, tool; users: others who work with it) and `life.mend{ kind = "boat", by = "mu", days = 2, price = 20 }` (who mends that kind, how long, how much). While one is broken its owner and users cannot work; the owner takes it to whoever mends it, pays (what they lack is owed) and has it back after the days; with nobody to mend it, it stays broken until the god or a deed puts it right. Write people and places before the things that name them.
- What a making asks for, and what goods are good for (optional; without them anyone who makes a thing can, wherever they work):
  - life.make{ ..., needs = { "tool" or a thing's id or goods }, heat = 900 (degrees), at = a place or a kind of place, hard = 1 (how long it takes to learn; 2 twice as long), id, name = "打铁钉" (what the craft is called, when "做" and the goods' name is not it) }. life.place{ ..., heat = 1200 }: how hot the fire there gets; left out, by its kind (a smithy 1200, a bakery 300, a hearth 700). What the fire does not reach is not made there: do not ask for more than their fire has.
  - life.goods{ ..., does = { ... } }: only out of food (a meal: how many one is), burns (bundles of firewood one stands for), hot (degrees a hearth or forge reaches with it), warm (0 to 1, how much less they feel the cold), light (hours of work it gives after dark), heals (0 to 1, how much shorter an illness), standing (0 to 1, how much more others think of its owner), faster = { goods or way of making = 1.2 }, keeps = { goods = 1.5 } (so many times as long before it goes off), stuff = { goods = 1 } (used in place of it), builds = { like = "brick", faster = 1.2 }, carries = { like = "handcart", holds = 1.3, speed = 1 }, lasts (days in use). Someone who has a use for it buys one and uses it till it is worn.
  - life.knows{ who = "bao", make = "bread", skill = .5 }: someone knows a craft they do not live by (an old hand, a wife who has watched for years). Those a life.make names know theirs in full without it. Apprentices learn from their master, hands by watching, the last one who knows a craft takes it with them.
  - life.make{ ..., work = "grind", tend = .1 }: the kind of work it is, which a machine at the place where they work may do: grind, saw, pound, pump. tend: the part of the work that stays a hand's however strong the machine (feeding it, carrying away).
  - life.machine{ id = "mill", name = "风磨", owner = "he", at = "millhouse", drive = "wind", parts = { "sails", "gear", "millstone" }, wide = 14, fit = .5 }: a machine driven by the wind, by running water ("stream", with a "waterwheel"; the place must have water that falls) or by animals ("horse", with a "gin", and animals = { ids of life.animal that pull }). parts go in order from what drives it to the work. sails, waterwheel and gin turn; a gear changes how fast; a millstone (grind) is turned; a cam makes turning into pushing, which sawing (saw), hammer (pound), pump (pump) and bellows (blast: the fire at that place gets hotter) need. wide: metres its sails sweep; fit: how true it is made, 0 to 1; point = at(x, z) where it stands, when not at the place's own point. How strong it is comes out of these, the wind and the water of the day: do not say it. No wind, and they work by hand. It wears and breaks: write life.mend{ kind = "machine", by = ..., days = 3, price = 15 }, or it stays broken. Write one only where world.js has one built.
  - Nature of the world (optional; written once, before the first life.machine). life.nature{}: nature as it is, and people come upon what they do not know of it, dig, smelt, and join parts into machines of their own. life.nature{ made_up = 7 }: another nature, made up from that number, with forces and laws nobody has seen. Only when what was asked for is about discovery, mines, inventions, or a world whose nature is its own; without it nothing of this is there. Do not write what people will find: they do not know it, and neither do you say it.
  - life.goods{ ..., stuff = "coal", kg = 10 }: which stuff of nature the goods are (wood, stone, iron, coal, copper_ore, iron_ore ...), and what one weighs. What is dug and smelted needs both.
  - life.ground{ id = "seam", name = "煤坑", goods = "coal", at = "pit", holds = 60000 (how much there is), metre = 120 (how much a metre of going down gives), deep = 2 (metres down it begins), wet = .25 (water a day for each metre), per_hour = 4, grows = .6 (a wood: the share that stands which comes again in a year), hidden = true (nobody knows of it), under = "another ground" (come upon by digging that so deep) }: what lies in a place or stands on it. Who works it: life.make{ who, makes = "coal", per_hour = 4, ground = "seam" }. The deeper, the more water and the harder: that is worked out, do not say it.
  - With the residents' minds on they work out new things and better ways from the crafts, goods, fires and tools you write here: honest numbers and a few crafts with different stuffs and fires give them something to go on.
- Live a month (look's log) and read the two trade lines of each day: money should neither pile up nor run out for everyone; somebody short now and then is what makes things happen. With goods that are carried or go off, the log also says what came off the ship and when it was all in, what was still lying out at night, what went off and what the rain ruined.

## Animals

Horses, dogs, hens, a flock, what is wild: life.species, life.animal, life.herd, in the animals skill.

## Vehicles, lines, wild life

Carts, bicycles, cars, boats that go out, a train that comes by the clock, fish and rabbits that are counted: life.vehicle, life.thing, life.line, life.wild, in the vehicles skill. The player can ride, drive and row what stands about: their own, or hired by the day from its owner.

## Placed people and leaving

The god can have someone stand at a point, ask someone to leave, or change someone; the game writes that in placed.lua, which runs after life.lua. You do not write it; life_info shows them (placed, with at and who). To give such a person a home, work and a day, write them in life.lua under the same id: they live there from then on as you wrote.

## Mistakes

A wrong line fails at that line, saying what is wrong; a name that names nothing (a home that is not a place, a habit at a spot that is not there) fails after the run, saying which and what there is. Nothing is guessed.

# Lives

Ages, children, illness, healers, and a town that goes on for years: life.ages, life.person's age, sex and parents, life.illness, life.heal, in the lives skill.
