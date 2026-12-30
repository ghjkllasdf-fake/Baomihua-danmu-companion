import { describe, expect, it } from 'vitest';
import { sourceMatchesKnownSeason } from './season-identity';

describe('manual source season continuity', () => {
  it.each(['测试作品 第一季', '测试作品 第1季', '测试作品 Season 1', '测试作品 S01', '测试作品 S01E04', '没有季数的手动来源'])(
    'accepts a user-selected source compatible with the known season: %s', source => {
      expect(sourceMatchesKnownSeason(source, '测试作品 第1季')).toBe(true);
    },
  );
  it.each(['测试作品 第二季', '测试作品 第2季', '测试作品 Season 2', '测试作品 S02', '测试作品 S02E04', '测试作品 第1季 第2季'])(
    'rejects an explicit conflicting season: %s', source => {
      expect(sourceMatchesKnownSeason(source, '测试作品 第1季')).toBe(false);
    },
  );
  it('does not infer a conflict when the player season is unknown', () => {
    expect(sourceMatchesKnownSeason('测试作品 第二季', '测试作品')).toBe(true);
  });
  it.each([['第十季', 10], ['第十二季', 12], ['第二十季', 20], ['第一百零一季', 101]])(
    'compares Chinese season numbers in %s', (source, season) => {
      expect(sourceMatchesKnownSeason(`测试作品 ${source}`, `测试作品 第${season}季`)).toBe(true);
      expect(sourceMatchesKnownSeason(`测试作品 ${source}`, '测试作品 第1季')).toBe(false);
    },
  );
});
