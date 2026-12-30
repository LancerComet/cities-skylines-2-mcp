export interface ZoneInfo {
  name: string;
  /** How many growable buildings belong to the zone; missing with an older mod. */
  buildings?: number;
}

/**
 * The game keeps zones without a style ("Residential Low") next to the styled
 * ones ("EU Residential Low", "NA Residential Low", or one from an asset pack).
 * They can be painted, but no building belongs to them, so the land stays empty.
 * Returns the styled zones to paint instead, or nothing if the zone is fine.
 */
export function paintInstead(name: string, all: ZoneInfo[]): string[] {
  const wanted = name.trim().toLowerCase();
  const zone = all.find((other) => other.name.toLowerCase() === wanted);
  if (zone?.buildings) return [];
  const styled = all.filter((other) => other.name.toLowerCase().endsWith(` ${wanted}`) && other.buildings !== 0);
  // An older mod gives no counts. The game itself has both EU and NA for every
  // zone it splits by style, so one lone pack zone does not condemn the plain one.
  if (zone?.buildings === undefined && !["eu", "na"].every((style) => styled.some((other) => other.name.toLowerCase() === `${style} ${wanted}`))) return [];
  return styled.map((other) => other.name);
}

/** Says which of the wanted zones grow nothing and what to paint instead, or undefined if all are fine. */
export function emptyZoneProblem(wanted: string[], all: ZoneInfo[]): string | undefined {
  const problems = [...new Set(wanted)].flatMap((name) => {
    const styled = paintInstead(name, all);
    return styled.length ? [`'${name}' has no buildings of its own, so nothing would ever grow there; use ${styled.map((zone) => `'${zone}'`).join(" or ")}`] : [];
  });
  return problems.length ? `nothing was built or painted: ${problems.join("; ")}` : undefined;
}
