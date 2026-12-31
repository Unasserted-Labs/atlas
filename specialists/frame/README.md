# FRAME specialist

Use this specialist when contributing to [FRAME at 05ca105](https://github.com/Unasserted-Labs/frame/tree/05ca10535f15da28b92edec408625d7ffe95df85). The [maintained Markdown](FRAME.md) has 24 lessons covering 12 choices, including native versus web tray surfaces, renderer lifetimes, bridge commands, profile persistence and shutdown. Each lesson has a reason, conditions, a proposed check and a source path with line numbers at that revision. Read it directly or install it in ATLAS.

Two limitations deserve special attention. [Forced disposal bypasses consent](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/closing.md#L135-L139), so keep recoverable state outside the view. [Cancelling a typed command](https://github.com/Unasserted-Labs/frame/blob/05ca10535f15da28b92edec408625d7ffe95df85/docs/bridge.md#L70) cannot undo earlier side effects.

## Generate a review copy

From the ATLAS source root, use Python 3.10 or later to make a new review directory.

```sh
python3 specialists/frame/seed.py --output ../frame-review
```

The example writes a starter, one specialist and 24 Markdown proposals. It never launches ATLAS, makes a Git commit or approves a proposal. Read the files with your editor or open the review folder in Desktop. Optionally run `atlas --root ../frame-review verify` to check the format.

Confirm the sources and conditions before approving anything. To share reviewed decisions, use the folder's existing Git history or start one at its root. Commit only what you intend to publish. A consumer can then [pin the specialist](../../docs/portable.md#pin-a-dependency) using its ID `frame`. The [earlier benchmark](../../docs/frame-benchmark.md) used the host at its archived revision.
