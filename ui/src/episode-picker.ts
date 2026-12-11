import type { Episode } from './protocol';

// The service numbers an episode list by provider position, so a leading 先导片
// or 预告 can occupy "1" while the real first episode sits at "2". Titles carry
// the episode a person can verify; an entry whose title names no episode is extra
// material and must never stand in for one.
export function episodeNumber(episode: Episode): number {
  const value = Number(episode.episodeNumber);
  return Number.isSafeInteger(value) && value > 0 ? value : 0;
}

const playerNumber = (playerEpisode: number | null | undefined): number =>
  typeof playerEpisode === 'number' && Number.isSafeInteger(playerEpisode) && playerEpisode > 0 ? playerEpisode : 0;

export function pickEpisode(episodes: Episode[], playerEpisode: number | null | undefined): Episode | undefined {
  const target = playerNumber(playerEpisode);
  return target ? episodes.find(episode => episodeNumber(episode) === target) : undefined;
}

export function isPlayerEpisode(episode: Episode, playerEpisode: number | null | undefined): boolean {
  const target = playerNumber(playerEpisode);
  return target > 0 && episodeNumber(episode) === target;
}

export function defaultEpisode(episodes: Episode[]): Episode | undefined {
  return episodes.find(episode => episodeNumber(episode) > 0) ?? episodes[0];
}

export function episodeLabel(episode: Episode): string {
  const title = episode.episodeTitle ?? '未命名';
  const value = Number(episode.episodeNumber);
  return Number.isFinite(value) && value > 0 ? `${episode.episodeNumber}. ${title}` : title;
}
