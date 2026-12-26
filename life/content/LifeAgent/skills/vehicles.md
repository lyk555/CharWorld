---
name: vehicles
description: "Riding, driving and sailing, and what is wild: carts, bicycles, cars, boats, trains, balloons and aeroplanes and whose they are (life.thing, life.vehicle), lines that come by the clock (life.line), horses to ride, fishing boats that go out, and wild life that is only counted (life.wild: grass, fish, rabbits, rats, wolves)."
---
# What goes

You write that there is a cart, a boat, a car, whose it is and what it is for: it stands where it is kept and is seen there, and the program drives, rows, loads, hires and refuels it. (Boats the builder drew in world.js only lie there.) Whoever has one near takes it when it gets them there sooner, by the streets it fits; leaves it where they got off, and takes it home.

```lua
life.thing{ id = "wagon.liu", kind = "wagon", name = "大刘的马车", owner = "liu", at = "quay" }
life.thing{ id = "bike.he", kind = "bicycle", name = "小何的自行车", owner = "he", at = "h.he", dress = { body = {.2,.3,.5} } }
life.thing{ id = "boat.hai", kind = "boat", name = "阿海的船", owner = "hai", at = "pier3", point = at(31, 60), sails = at(78, 174) }   -- lies on the water at point; goes out to sails to fish
life.vehicle{ id = "tuk", like = "tricycle", name = "三轮摩托", by = "engine", fuel = "petrol", speed = 9, holds = 6 }
life.line{ id = "mail", vehicle = "train", name = "十点的火车", at = "station", every = 2, hours = {10, 17}, stays = 20, fare = 3 }
life.line{ id = "noon", vehicle = "train", name = "午班火车", at = "station", hours = {16}, stays = 30, fare = 5,
  comes = { by = { at(-500, 60), at(-120, 60), at(-8, 60) }, takes = 22 }, goes = { by = { at(-8, 60), at(220, 60), at(500, 60) }, takes = 30 },
  onward = { land = "e1", line = "west", name = "赤陶" } }
```

- The common kinds, ready as they are: handcart, wheelbarrow, wagon, carriage, oxcart, sledge, bicycle, tricycle, motorbike, car, truck, bus, train, tram, rowboat, boat (a fishing boat), sailboat, ship, ferry, steamer, balloon, airship, aeroplane. `life.vehicle` only for what is different here or there is none of: `id`, `like` (the one it starts from), and what changes.
  - `goes`: wheels, rail, water, air. `by`: rider (whoever is on it tires), draught (animals pull it: `needs = { horse = 1 }`), engine (burns `fuel`, a good, `burns` of it a kilometre, `tank` full), wind. `road`: narrow (wherever people walk) or wide (streets a cart fits).
  - `seats`, `holds` (loads: what one back carries), `speed` (metres a second), `quickens`, `turns` (the least circle, metres), `leans` (two wheels), `lifts`: straight or runway, `runway` (metres), `loud` (metres it is heard: engines and hooves frighten animals), `long`, `wide`, `high`.
- `life.thing`: `at` is where it is kept (a place); `point` = the very spot, for a boat a point on the water beside where one gets in; `face` = which way it stands; `users` = others who may take it; `dress` = { body, trim }, its colours. Things break and are mended (life.mend{ kind = "wagon", ... }).
- Pulled ones need the animal: one of the owner's own (life.animal, the animals skill), kept near. A horse alone is ridden by its owner.
- A cart takes many loads at once: whoever carries goods from the quay and has one goes with it instead of on his back.
- Fuel is a good like any (life.goods, sold by someone or it cannot be bought); with none of the name in life.goods the engine asks for nothing.
- A `boat` with `sails` = where it fishes goes out with its owner before dawn and comes back in the forenoon with the catch; in a storm it stays in. A person who fishes keeps `doing = "fish"` in the day; without `sails` they fish as before.
- `life.line`: `at` one place: it comes from outside at each of `hours`, stands `stays` minutes, goes (`point`, `face`: the very spot it stands at and which way, on its rails or beside its pier; without them it finds room near the place); give the ones who would be there at that hour a reason in their day. Where rails are built, let it keep to them: `comes = { by = {...}, takes = 12 }` are points along them from the border of the land to the very spot it stands at, `goes` from that spot (the same one) to the border, `takes` the minutes from end to end (12 unless said); a point every twenty metres or so in a bend, only the ends of a straight. It points the way it goes, never turns round, and `point` and `face` need not be said. `comes` alone: its run ends here; `goes` alone: it begins here. `onward = { land, line, name }` with `goes`: which part of the land it comes to there (`""` the first), which line of the town there it is from the border on, and the station one buys a ticket to. The two lands must agree: the rails meet at the border, and hour + stays + takes here is hour - takes there. `stops = {...}`, two or more: it goes round them in the town, and people ride for `fare`. The goods the town buys and sells outside come by `life.ship` (the life skill): a big ship, or with `vehicle = "train"` in it, the train, at the station.
- The player drives, rides and flies all of these, and buys a ticket for a `life.line` or the ship while it stands at a stop: round the town to where it goes; with `onward`, one way to the next station, sitting in it over the border, and on from there if they do not get off; or from one that only leaves the town, out and back with the next coming (so a line that goes out had better come every day or two). An aeroplane needs some fifty metres of level open ground before it (`face` along it) and room to come down again; a balloon or an airship, an open place wider than it is.
- Give vehicles to the few who have a use for them. In narrow streets they are left at the edge.

# What is wild

```lua
life.wild{ species = "cod" }
life.wild{ species = "rabbit", much = .6 }
life.wild{ species = "wolf", much = .3 }
```

What is wild is not lived one by one but counted, patch by patch of ground, by the hour: grass grows and is eaten, rabbits and fish breed, wolves live off rabbits. `much` is against the usual of the kind (1). It ties to the town: too much fishing thins the fish and the catch; rats eat the stores (a cat keeps them down); gulls take fish lying out; wolves come for the sheep when the wood is empty. Out in the open the player meets the big ones, deer and wolves, as they are: deer run, a starved wolf goes for somebody alone; a small place needs `much` of 1.5 or more for there to be any about. Name only what fits the place. A flock's pasture is eaten down where too many graze.

- How a kind spreads by a rule of its own: `life.species{ id = "rabbit", spreads = "return v * 1.002 + .1 * (around - v) - .02 * eaters" }`: the body of a function run for each patch each hour: v (how many are there), food (kilograms), eaters, around (the mean of the patches beside), degrees, season (0 spring .. 4), hour, day, rain; it returns how many there are an hour on.
