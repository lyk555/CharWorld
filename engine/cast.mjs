// Who is in the world and what they wear. Read by the game and by every worker that draws people.
import {people} from './world.mjs'
import {wear} from './flesh.mjs'
export const dressed=p=>['top','skirt','hat','hood','robe','cloak'].some(k=>p[k]!==undefined)
for(const p of people)if(p.c!=='@'||dressed(p))wear(p.c,p)
