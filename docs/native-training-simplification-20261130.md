# Native training simplification — integration candidate

Companion Rules Core PR #238 implements the initial native calculation changes.
This draft sends no Skill ranks or Competency proficiency in native primary and verified requests, exposes no native Skill rank allocation fields, and removes native Competency proficiency markers and details. Existing stored inputs are not deleted. Historical presentation paths are not changed intentionally.

Do not merge independently. The Core catalog/grant and Life Experience audit, mutation endpoint rejection of retired native inputs, saved-state migration, related workflows and tests remain outstanding. Existing explicit Competency levels and applicable Skill proficiency/modifiers are preserved. Coordinate exact Core/Sheet pins before integrated acceptance; PR #108 separately removes generic Competency rolling and should be reconciled before merge.

## Coordinated candidate

Native state mutation rejects newly submitted Skill rank and Competency proficiency records. Existing inputs remain deletable and their retired effects are ignored. Generic storage remains intact for historical compatibility. Native presentation and contract tests have been reconciled; PR #108 is included by ancestry. Integration workflows pin Rules Core `248c6111a6cf4bc41e3ed354793a926f9be34fee`. Manual manufacturing IsQualified is a distinct procedure-specific input and is unchanged. Do not merge until all applicable CI has passed and remaining contract compatibility and Adaptable Learning have been reviewed.

Browser acceptance checks the newly converted Street-Raised Cooking grant and rejection of retired state writes without mutation. The Adaptable Learning native rank schedule is retired in the pinned Core; its replacement and load remain a Rules Core design dependency.

Self-review: integrated workflows now pin the same coordinated Core candidate for later PRs and manual runs, not a superseded pre-simplification revision. Native smoke still tests deployed Core main for unrelated branches. Core must merge before Sheet. The retained Human trait is explicitly recognized as retired, not executable. The Core candidate must pass CI before merge.
