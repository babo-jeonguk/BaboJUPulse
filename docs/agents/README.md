# Agent operations

Start with [AGENTS.md](../../AGENTS.md#routing) for action-specific reading. The common workflow is adapted from [BaboJUGitInit at cbd4a09](https://github.com/babo-jeonguk/BaboJUGitInit/tree/cbd4a09a80fd2d448aaec667f7b368a396f0fc01/templates/%7B%7Bcommon%7D%7D).

| Stage | Pulse adaptation |
| --- | --- |
| [Design](workflow-design.md) | Check Windows and provider assumptions against evidence and ADRs. |
| [Implementation](workflow-implementation.md) | Validate the committed change with the repository scripts. |
| [Review](workflow-review.md) | Keep independent approval tied to the reviewed SHA and [report](templates/review-report.md). |
| [Pull request](workflow-pull-request.md) | Run CI alongside review on a draft and merge only the verified head. |

Use [verification](verification.md) to select checks and [quality gates](quality-gates.md) for enforcement. The [documentation guide](documentation.md) identifies the owner of each fact.
