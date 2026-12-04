# Visual PDF regression workflow

## Reference and scope

The initial reference is commit `a24cbdc104a5505478df41f4057860b02b1ae240` (merged PR #12). The user reported all 12 Windows/WSL validation steps passing, 260 tests, 95.83% line coverage and 91.44% branch coverage. That establishes a functional baseline, not a prior visual review. The first successful comparison must be inspected before the visual baseline is accepted.

The reference SHA and fixed 144 DPI are versioned in `scripts/visual-regression/reference.json`. Reference images are regenerated from this pinned revision on the same host as the candidate, rather than committing platform-dependent raster files. Both builds run from independent Git archives on the native temporary filesystem. Neither uses existing bin/obj products. No reference is derived from the current candidate, and no files in either tracked source tree are overwritten.

## Scenarios

| Scenario | Visual contract |
| --- | --- |
| markdown-standalone | Headings, typography, Unicode accents, lists, table, local SVG, long code line, links and explicit page break |
| markdown-stationery-left | Same content, distinct first/continuation stationery, left-aligned footer |
| markdown-stationery-center | Same content with centered footer |
| markdown-stationery-right | Same content with right-aligned footer |
| markdown-diagrams-forms | Styled flowchart, fixed-date timeline and signature form appearances |
| existing-pdf | Preserve source text and colored shapes under distinct stationery, page numbering |
| existing-pdf-rotated | Preserve rotation, source content and stationery geometry |
| existing-pdf-scaled | Proportionally fit Letter stationery to A4 source pages |

Fixtures are synthetic and deterministic. No current dates, customer documents, proprietary fonts or remote resources are used. Existing PDFs and stationery are generated independently of the application by a small geometric PDF fixture writer. Both revisions use the same test inputs and configuration, including margins, font family, fit policy and number alignment.

## Run

Install Python 3.10+ and Poppler with `pdftoppm` available on PATH on the host running the visual tests. Git must contain the pinned reference commit, and the .NET SDK/runtime must satisfy global.json. Restore uses the configured NuGet sources. No network downloads are performed by the visual scripts other than the normal .NET restore performed by publish. Use a clean committed checkout.

```powershell
# Native host validation (Windows Python executable: python; Linux: python3)
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeVisualRegression

# Both Windows and WSL
pwsh ./scripts/Invoke-Validation.ps1 -IncludePublish -IncludeWsl -IncludeVisualRegression

# WSL-only visual and full .NET validation
pwsh ./scripts/Invoke-WslTests.ps1 -IncludeVisualRegression
```

The optional gate first runs independent Python unit tests, including a real Poppler translation/rotation check, then builds and compares both revisions. Without the switch, the existing mandatory .NET tests, coverage floors, audit, build, format and other selected validation steps are unchanged.

Standalone:

```powershell
python -m unittest discover -s scripts/visual-regression -p 'test_*.py' -v
python scripts/visual-regression/verify.py
```

Use python3 on Linux. Missing tools, missing Git history, dirty source, publication failures, invalid raster files, missing or additional pages, dimensions or changed pixels fail the requested gate. No test is silently skipped.

## Review and reference changes

Open the generated `index.html` in the report directory. Inspect each first and continuation page in the reference and candidate columns. Review typography, clipping, page breaks, stationery, diagram text and form appearances. Click images for full resolution. The corresponding PDFs and configuration files remain available. Magenta marks every changed pixel in equal-size pages; JSON includes changed pixel counts and inclusive bounding boxes. Missing pages or changed dimensions are shown side by side without rescaling.

A passing comparison means the candidate matches the pinned revision in the current rasterizer environment. It does not prove that the reference itself is correct. The initial reviewer must record acceptance in the pull request. When an intentional rendering change is made:

1. Run the existing comparison; inspect the differences and verify the corresponding structural/behavioral MSTest tests.
2. Review and approve the intended new visual output in the PR. Keep the failure report as review evidence.
3. After the reviewed rendering change is merged, advance the reference SHA in a dedicated, reviewed commit. Never pin an unreviewed working tree, branch name or arbitrary candidate to hide a regression.
4. Re-run the comparison on Windows and Linux.

## Reports and portability

The output directory contains `summary.json`, `index.html`, reference/candidate/differences directories, revision and SDK details, renderer version, fixture hashes and build/CLI/rasterizer logs. Standalone runs use `artifacts/visual-regression/`; the validation switch uses `artifacts/validation/<run>/visual-regression/`. WSL reports are copied through the existing wrapper.

The same-host approach controls for OS font substitution, rasterizer versions and antialiasing within each run. It is not a cross-OS pixel-identity requirement, nor does it detect a simultaneous change in both renderings caused solely by the rasterizer or installed fonts. SDK/rasterizer and host upgrades require reference review. Pixel equality cannot validate invisible annotations, accessibility, embedded metadata, bookmark targets or field editability; the existing PDF structural and behavior tests remain mandatory. The initial reference images and real .NET end-to-end gate require local execution and review.
