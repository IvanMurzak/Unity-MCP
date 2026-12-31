/** Unity's release channels: alpha < beta < final/China < patch < experimental. */
const RELEASE_ORDER: Readonly<Record<string, number>> = { a: 0, b: 1, c: 2, f: 2, p: 3, x: 4 };

function versionParts(version: string): (number | string)[] {
  return (version.match(/\d+|[a-zA-Z]+/g) ?? []).map((token, index) => {
    // In MAJOR.MINOR.REVISION<channel><build>, the channel precedes its build number.
    const channel = index === 3 ? RELEASE_ORDER[token.toLowerCase()] : undefined;
    return channel ?? (/^\d+$/.test(token) ? Number(token) : token);
  });
}

/** Numeric-aware Unity version order. Negative when a < b, positive when a > b. */
export function compareUnityVersions(a: string, b: string): number {
  const aParts = versionParts(a);
  const bParts = versionParts(b);
  for (let i = 0; i < Math.max(aParts.length, bParts.length); i++) {
    const ap = aParts[i];
    const bp = bParts[i];
    if (ap === undefined) return -1;
    if (bp === undefined) return 1;
    const difference = typeof ap === 'number' && typeof bp === 'number'
      ? ap - bp
      : String(ap).localeCompare(String(bp));
    if (difference !== 0) return difference;
  }
  return 0;
}
