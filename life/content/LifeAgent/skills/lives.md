---
name: lives
description: "Ages, children, illness and death: how old everyone is and whose child (life.person's age, sex, parents; life.kind's ages), the stages of a life (life.ages), a kind for the children, illnesses (life.illness), who heals and helps at births (life.heal), names for those born here (life.names); and what the town does with them by itself over the years"
---
# Lives

With ages in it a town lives on its own: people have birthdays, children are born, grow up, learn a trade, marry and move out; the old weaken and die; illness goes round; what the dead had goes to their own. Without any age nobody grows a day older. Give ages when a town is to last, or when the player speaks of families, children, the old, illness, years. A year is the calendar's four seasons.

```lua
life.ages{ child = 3, youth = 12, adult = 16, old = 55 }        -- when one walks, helps at work, is grown, is old (these are the usual)
life.person{ id = "zhou", name = "老周", ..., age = 46, sex = "man" }
life.person{ id = "zhous", name = "周嫂", ..., age = 43, sex = "woman" }
life.bond("zhou", "zhous", .8, "两口子")                         -- husband and wife: the words say so
life.kind{ id = "child", name = "孩子", who = "children of a harbour town, three to eleven: patched shirts, short trousers, bare or wooden-shod feet, tangled hair, boys and girls" }
life.person{ id = "zhou.1", name = "小麦", kind = "child", home = "h.bakery", age = 7, sex = "girl", parents = { "zhou", "zhous" }, nature = { curious = .8 } }
life.kind{ id = "fisher", ..., ages = { 20, 48 } }               -- a kind: each of them somewhere between
life.heal{ who = "wu", price = 4, helps = .6, birth = true }     -- she treats the ill, and helps at births
life.names{ boys = { "大海", "阿潮" }, girls = { "小满", "阿贝" } }   -- for those born here (left out: the usual ones)
```

- As soon as one age is written, everyone has one: write those of the people with names (an old man's about says he is old: let his age say so too), and ages for each kind. Parents are written before their children, and are old enough.
- A child needs no days (life.habit) and no work: small ones play at home and where other children are; from youth on they help at a parent's work and learn it; grown, they take a place that is free, or go on with the parent's. An in-arms child (under child years) is seen on nobody's street: it is with whoever holds it.
- The look of children: write one kind for them, id "child" (or two, "boy" and "girl"), its words the size and clothes of children here. Those born later are of that kind till they grow up; without it they look like small copies of nobody: they take a parent's look.
- A child eats half a meal. With life.goods a family with many small ones needs earners: a town with twice the mouths and the same boats goes hungry. For each three or four children, one more who fishes, bakes or grows food.
- Families make a town: couples (say so in the bond), children with both, some old ones in the house, some widowed, some alone. Ages spread out: a town all of forty dies out together.

# Illness

There already are, by id: chill (风寒: of cold and wet), flux (痢疾: of food gone bad), consumption (痨病: slow, seldom, of want), childbed (产后热), plague (瘟疫: comes only when someone brings it). They need nothing written. To change one, or add one:

```lua
life.illness{ id = "marsh", name = "瘴气病", catch = { summer = .01, wet = .1 }, spread = 0, hidden = 1, days = { 5, 9 }, harm = .06, lays = true, safe = 60, cure = "bitterroot" }
```

- catch: the chance a day of coming by it: cold, wet (all day so), weak (no strength left), foul (having eaten what was off), birth, and spring, summer, autumn, winter for anyone. spread: the chance an hour in one room with someone who has it (.01 little, .05 a great deal). hidden: days passed on before it shows. days: how long. harm: how much of a whole strength (1) it takes a day; the nursed, the treated and the strong lose less. lays: it keeps one in bed. safe: days one does not take it again after (-1: never again). cure: a good that helps against it. like = another illness, to begin from.
- An illness that takes more than it leaves time to mend kills: harm times days near 1 is a plague, .3 a bad week for anyone but the weak.

# What the town does by itself

- Strength (0 to 1) goes down with hunger, cold, illness, toil and age and comes back with food and rest. The laid-up are nursed by their own; a healer comes, and is paid.
- Someone dies: their own hear of it, mourn, the town buries them; coins, tools, debts and house go to wife or husband, then children; a shop goes to who can run it, or shuts.
- Couples have children as they are minded and can feed them. The grown look for someone; the old stop working and are kept by their children.
- The player ages too, and falls ill, but never dies of it.
