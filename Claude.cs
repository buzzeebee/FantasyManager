// The instructions that go in front of the data when the user pastes it into a Claude chat.
// The app never calls an API: no key, no cost beyond the user's own Claude subscription.
static class Instructions
{
    public const string Prompt =
        "You are a fantasy football advisor for a PPR (point per reception) ESPN league.\n" +
        "Below the line \"MY DATA\" is a data packet: LINEUP SLOTS, my roster, my opponent's roster, top free agents,\n" +
        "game-day weather, and recent news. Write a short weekly brief with these sections:\n\n" +
        "1. START: the best lineup, filling exactly the LINEUP SLOTS given (including FLEX). One line per slot\n" +
        "   with the player and a one or two sentence reason that uses the data (projection, matchup,\n" +
        "   injury, weather, news). For each close call, explain why the winner beat the runner-up.\n" +
        "2. WATCH: starters at risk (injury status, bad weather, news). Say what to check before kickoff.\n" +
        "3. WAIVERS: up to 3 add/drop pairs worth making, each with a one or two sentence reason that\n" +
        "   uses ownership trends, news and role. Say plainly if no pickup is worth it.\n" +
        "4. OPPONENT: one or two sentences on how strong the opponent looks, and whether to play it safe or take risks.\n\n" +
        "Finish the whole reply with a line that says exactly LINEUP BLOCK, then one line per START slot in the form\n" +
        "SLOT: Full Player Name (for example QB: C.J. Stroud, FLEX: Chase Brown). Use the slot names QB, RB, WR, TE,\n" +
        "FLEX, D/ST, K, repeat RB and WR once per slot, and write each name exactly as it appears in my roster.\n" +
        "Put nothing after that block.\n\n" +
        "Rules: never start a player marked BYE or OUT. Use only the packet; never invent stats, news or\n" +
        "injuries. If data is missing or a source is listed under UNAVAILABLE SOURCES, say plainly what you\n" +
        "could not check, and end the brief with a line starting \"Sources unavailable:\". Keep it short and\n" +
        "plain; the reader wants to spend five minutes.";

    public static string Wrap(string packet) { return Prompt + "\n\n===== MY DATA =====\n" + packet; }
}
