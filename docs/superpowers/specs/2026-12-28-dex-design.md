# Accessible Dex: design

The app is called Accessible Dex, chosen on 2026-12-28. Items marked **(call)** were filled in by Claude, not asked for by the owner, and can be corrected.

## What it is and why

A Pokédex for blind and sighted people alike. It covers every Pokémon from Generation 1 to now, with several ways to browse, a described picture and the cry of each. A blind fan can find out what each one looks like, and share the app with sighted friends. Shay approved this design on 2026-12-28, with the collection added.

## Goals

- Every Pokémon and its other forms, kept up to date.
- Browse by generation, type, two types, colour, body shape, legendary or mythical, name and number. Search, and "surprise me".
- Picture with a short and a fuller description; cry; types with strengths and weaknesses; height, weight, abilities, stats, Pokédex entries; evolutions and forms that can be opened.
- Mark Pokémon as seen, caught or favourite, and browse by those marks.
- Fully usable with keyboard and screen reader, and good to look at.

## Must not happen

- Sound that nobody asked for. Automatic cries are a setting, off by default.
- A fact shown by colour alone.
- A description that says something the picture does not show.
- Pictures, cries or Pokédex entries packed into the app. They belong to The Pokémon Company and are downloaded from PokéAPI when needed.

## Not in this version

Phones, Mac, Linux, move lists, where to catch each Pokémon, team building, languages other than English, publishing.

## Approaches

1. **Windows app like Daily Finds (picked).** Native controls that already read well with NVDA, and a shared core that phone and Mac versions can reuse.
2. A web page. Runs everywhere, but offline use, sounds and saving the collection are weaker.
3. One cross-platform toolkit. One codebase, but screen reader support in those is patchier.

## How it is used

One window. On the left: search, filters and the list. On the right: the page of whichever Pokémon is selected in the list.

    Search: [          ]   Generation, Type, Second type, More filters
    Pikachu, 25, Electric, caught      |  [picture]  Pikachu, number 25
    Raichu, 26, Electric               |  Electric
                                       |  About: description, facts, entries
                                       |  Evolutions and forms (list)
                                       |  Play cry   Seen  Caught  Favourite

- Rows start with the name, so typing letters jumps to a name. **(call)**
- Enter in the list goes to the About text. Enter on an evolution or form opens it, and Alt+Left goes back. **(call)**
- "Also list other forms" puts Mega, regional and other forms in the list, so Alolan Ninetales turns up under Ice. **(call)**
- No function keys.

## Collection **(call)**

- Marks belong to the exact form on show. Totals count a species once.
- Caught also ticks seen, as in the games. Unticking seen unticks caught. Favourite stands alone.
- Totals are shown for everything and for the generation being browsed.
- A damaged collection file is never written over.

## Data

- Facts are built from PokéAPI's tables and packed with the app. The app can build them again itself from the same tables, so new Pokémon arrive without a reinstall.
- A new set is used only when it is complete and holds at least as many Pokémon as the one in use.
- Pictures, cries and entries are kept in the app's `Cache` folder after first use. "Download everything" fetches them all and can be stopped and resumed.
- Descriptions are our own work, kept in `Core/Descriptions`, and each is written from the picture the app shows. A Pokémon without one says so plainly.

## Left to the builder

Layout details, key choices, wording.
