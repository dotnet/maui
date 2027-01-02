# Contributor and agent branch routing

Choose the intended pull request base **before starting a new change**:

| Work | Initial PR base |
| --- | --- |
| New features, API changes, and .NET 12 work, including .NET 12 fixes | `main` |
| .NET 11 servicing fixes | Literal `net11`, for review |
| Older servicing, release integration, infrastructure, or documentation | The branch designated for that work; do not guess |

For a .NET 11 fix, start from `net11`, not next-major `main`. After approval, a
maintainer manually retargets the PR to the active candidate branch (`candidate/<band>-srN`),
validates CI on that final base, and merges there. Agents must not retarget or
merge PRs. Individual fixes are not merged directly into `net11`; merging the
candidate PR into `net11` is separate release work. There are no inflight lanes.

Read [.github/CONTRIBUTING.md](.github/CONTRIBUTING.md) and resolve current roles
from [eng/release-rollover.json](eng/release-rollover.json). Follow
[docs/ReleaseBranchWorkflow.md](docs/ReleaseBranchWorkflow.md); do not hard-code
an inflight SR number or treat historical `net11.0` as literal `net11`.
The highest retained `netN.0` name is not the development target. Read the
selected branch's `global.json` for its SDK; migration status does not change
the intended PR route.

If the issue's intended release is unclear, ask a maintainer before selecting a
base. Respect an explicitly assigned release branch and applicable
[Copilot instructions](.github/copilot-instructions.md) and
[path-specific instructions](.github/instructions).

# Before / after visual evidence

Every pull request description must contain the template's **Before / After
Visual Comparison** section, showing the same reproduction before and after the
change. Prefer videos recorded on a simulator, emulator or device; use
screenshots only when a video is not possible. Pull requests without this
comparison will not be accepted.

Agents must actually run the scenario and capture this evidence themselves.
Never fabricate, reuse or describe media you did not capture, and never claim
the issue was reproduced or fixed without it. If you cannot run the affected
platform, say so in the PR and leave it for a human to supply the comparison;
do not mark the PR ready until the evidence is present. There are no
exceptions and "N/A" is not accepted; for a change without UI, capture the
observable before and after behavior (app, terminal, build or test output). See
[.github/CONTRIBUTING.md](.github/CONTRIBUTING.md#before--after-visual-evidence-required).
