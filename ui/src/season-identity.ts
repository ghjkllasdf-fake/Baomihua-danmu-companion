function seasonNumber(text: string): number | null {
  if (/^\d+$/u.test(text)) {
    const value = Number(text);
    return value > 0 && value <= 999 ? value : null;
  }
  let total = 0, digit = 0;
  for (const char of text) {
    const value = char === '〇' ? 0 : char === '两' ? 2 : '零一二三四五六七八九'.indexOf(char);
    if (value >= 0) { digit = value; continue; }
    if (char === '十' || char === '百') { total += (digit || 1) * (char === '十' ? 10 : 100); digit = 0; continue; }
    return null;
  }
  const value = total + digit;
  return value > 0 && value <= 999 ? value : null;
}

// An explicit conflict forbids automatic following; a user-bound source without
// a season marker remains usable because the user already selected its episode.
export function sourceMatchesKnownSeason(sourceTitle: string, playerTitle: string): boolean {
  const player = / 第([1-9]\d{0,2})季$/u.exec(playerTitle);
  if (!player) return true;
  const expected = Number(player[1]);
  const source = sourceTitle.normalize('NFKC');
  const pattern = /第\s*([0-9零〇一二两三四五六七八九十百]+)\s*季|(?<![A-Za-z0-9])Season[ ._-]*(\d{1,3})(?![A-Za-z0-9])|(?<![A-Za-z0-9])S(\d{1,3})(?:[ ._-]*E\d{1,4}|(?![A-Za-z0-9]))/giu;
  const seasons = [...source.matchAll(pattern)].map(match => seasonNumber(match[1] || match[2] || match[3]));
  return seasons.every(season => season !== null && season === expected);
}
