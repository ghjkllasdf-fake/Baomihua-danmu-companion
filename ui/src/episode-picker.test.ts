import { describe, expect, it } from 'vitest';
import { defaultEpisode, episodeLabel, isPlayerEpisode, pickEpisode } from './episode-picker';
import type { Episode } from './protocol';

const pilot: Episode = { episodeId: 'pilot', episodeTitle: '先导片' };
const first: Episode = { episodeId: 'e1', episodeNumber: '1', episodeTitle: '第1集' };
const second: Episode = { episodeId: 'e2', episodeNumber: '2', episodeTitle: '第2集' };
const episodes: Episode[] = [pilot, first, second];

describe('episode picker', () => {
  it('selects the episode a title names instead of the entry before it', () => {
    expect(pickEpisode(episodes, 1)).toBe(first);
    expect(pickEpisode(episodes, 2)).toBe(second);
  });
  it('never treats an unnumbered extra as an episode', () => {
    expect(pickEpisode([pilot], 1)).toBeUndefined();
    expect(isPlayerEpisode(pilot, 1)).toBe(false);
    expect(isPlayerEpisode(first, 1)).toBe(true);
  });
  it('keeps unnumbered movie entries selectable only as the default', () => {
    const movie: Episode = { episodeId: 'movie', episodeTitle: '正片' };
    expect(defaultEpisode([movie])).toBe(movie);
    expect(pickEpisode([movie], 0)).toBeUndefined();
    expect(pickEpisode([movie], null)).toBeUndefined();
  });
  it('starts a manual selection at the first real episode rather than an extra', () => {
    expect(defaultEpisode([pilot])).toBe(pilot);
    expect(defaultEpisode(episodes)).toBe(first);
  });
  it('shows no fabricated index for extra material', () => {
    expect(episodeLabel(pilot)).toBe('先导片');
    expect(episodeLabel(first)).toBe('1. 第1集');
    expect(episodeLabel({ episodeId: 'special', episodeNumber: 'S1', episodeTitle: '特别篇' })).toBe('特别篇');
    expect(episodeLabel({ episodeId: 'half', episodeNumber: 1.5, episodeTitle: '番外' })).toBe('1.5. 番外');
    expect(episodeLabel({ episodeId: 'untitled' })).toBe('未命名');
  });
});
