/** Core-authored descriptive sidecars are not mechanics or evidence of acquisition. */
type Obj = Record<string, unknown>;
const obj = (v: unknown): v is Obj => v !== null && typeof v === "object" && !Array.isArray(v);
export function authoredDescription(value: unknown): string | undefined {
    if (typeof value !== "string" || !value.trim()) return undefined;
    return /[{}]/.test(value) ? "Description configuration unresolved." : value;
}
export function traitDescription(sidecar: unknown, occurrenceId: unknown, traitId: unknown,
    value: unknown, alternate = false): string | undefined {
    const authored = obj(value) ? (alternate && obj(value.alternateStrikeMode)
        ? value.alternateStrikeMode.description : alternate ? undefined : value.description) : undefined;
    if (typeof occurrenceId !== "string" || typeof traitId !== "string" || !Array.isArray(sidecar))
        return authoredDescription(authored);
    const matches = sidecar.filter(x => obj(x) && x.occurrenceId === occurrenceId && x.traitId === traitId);
    if (matches.length !== 1) return authoredDescription(authored);
    const projection = matches[0][alternate ? "alternateStrikeModeDescriptionPresentation" : "descriptionPresentation"];
    if (projection == null) return authoredDescription(authored);
    if (obj(projection) && projection.validTemplate === true && projection.isResolved === true &&
        Array.isArray(projection.unresolvedPaths) && projection.unresolvedPaths.length === 0 &&
        typeof projection.text === "string" && !/[{}]/.test(projection.text))
        return projection.text;
    return "Description configuration unresolved.";
}
export function offerDescriptions(sidecar: unknown, occurrenceId: unknown, traitId: unknown, value: unknown): string | undefined {
    const offers = obj(sidecar) ? sidecar.offers : undefined;
    const text = traitDescription(offers, occurrenceId, traitId, value);
    const alternate = traitDescription(offers, occurrenceId, traitId, value, true);
    return [text, alternate ? "Alternate strike: " + alternate : undefined].filter(Boolean).join("\n") || undefined;
}
export function manifestedDescriptions(sidecar: unknown, grant: unknown, scope: "underlying" | "current" | "independent"): string | undefined {
    if (!obj(grant) || !obj(grant.identity)) return undefined;
    const entries = obj(sidecar) && obj(sidecar.manifested) ? sidecar.manifested[scope] : undefined;
    const text = traitDescription(entries, grant.id, grant.identity.mechanicalDefinitionId, grant.effectiveValue);
    const alternate = traitDescription(entries, grant.id, grant.identity.mechanicalDefinitionId, grant.effectiveValue, true);
    return [text, alternate ? "Alternate strike: " + alternate : undefined].filter(Boolean).join("\n") || undefined;
}
