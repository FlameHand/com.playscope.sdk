# What blocks a review

One list for both sides: the builder reads its own diff against it before it opens the review unit, the reviewer and its
lenses block on nothing else.

**The bar.** Work is acceptable when it does what the card asks, is safe for the game it runs in, and follows the rules of
this package. It does not have to be perfect. Each line below is a harm with a place, never a taste:

1. **Wrong result** — a criterion the code does not meet, an inverted condition, a state it never leaves, an event lost,
   doubled or out of order, a failure swallowed or neither logged nor returned.
2. **Async and threads** — a task nobody awaits, a token not passed down, work that goes on after a stop, shared state
   touched from two threads without a guard, a Unity call off the main thread.
3. **Contract** — a public member, a wire field, an event name, a file on disk or a setting changed while a game, the
   backend or a file of an older version still reads the old one.
4. **The game pays** — an exception that reaches the game; an allocation, a lock or a search every frame; file or network
   work on the main thread; a wait on quit or on pause.
5. **Growth** — a queue, a file, a log or a retry without a bound.
6. **Lifetime** — a subscription, stream, timer or token source taken and never given back on every way out.
7. **The package** — a file without its `.meta`, a guid changed, a native plugin switched on in the package, a file a game
   would import that is only ours, a dependency on an optional Unity package.
8. **Private data** — personal data or a secret that leaves the device unmasked; a customer's name, a server address or a
   key in the code, a document or the branch, which is public.
9. **Rules** — a sentence of a file of `.claude/rules/` broken. The finding quotes the file, the heading and the sentence;
   what no rule says is not a finding, and neither is a break of *Formatting* or *Naming*: say it as a remark.
10. **Proof and tests** — a criterion without proof, a proof taken on another head, or a test that does not earn its place
    (`.claude/rules/coding_rules.md` §A Test Earns Its Place): name the question it fails; the fix is to delete it.

Style, naming, "could be nicer", a case nobody can trigger and extra hardening block nothing: they send nothing back and
file no card.
