import { emptyPlayer, type Player } from './model';
import { canonicalPlayerSeason } from './season-identity';

export interface PlayerObservation { player: Player; identityEpoch: number; bindingEpoch: number; knownSeason: number | null; previousBindingSeason: number | null }
export const initialPlayback: PlayerObservation = { player: emptyPlayer, identityEpoch: 0, bindingEpoch: 0, knownSeason: null, previousBindingSeason: null };

export function seasonMetadataOnly(left: string, right: string): boolean {
  const suffix = / 第[1-9]\d{0,2}季$/u;
  const leftHasSeason = suffix.test(left), rightHasSeason = suffix.test(right);
  const leftBase = left.replace(suffix, ''), rightBase = right.replace(suffix, '');
  return Boolean(leftBase.trim()) && leftHasSeason !== rightHasSeason && leftBase === rightBase;
}

// Advance at message receipt, not in an effect: a render may skip intermediate identities.
export function observePlayer(previous: PlayerObservation, player: Player): PlayerObservation {
  const revisionChanged = player.mediaRevision !== previous.player.mediaRevision;
  const sameMedia = player.mediaRevision > 0 && !revisionChanged;
  const oneRevisionEpisodeChange = Boolean(player.title) && player.episodeNumber !== null && previous.player.episodeNumber !== null &&
    player.episodeNumber !== previous.player.episodeNumber && player.mediaRevision === previous.player.mediaRevision + 1;
  const currentSeason = canonicalPlayerSeason(player.title);
  const priorSeason = previous.knownSeason ?? previous.previousBindingSeason;
  const conflictingSeason = (sameMedia || oneRevisionEpisodeChange) && priorSeason !== null && currentSeason !== null && priorSeason !== currentSeason;
  const titleChanged = player.title !== previous.player.title && !((sameMedia || oneRevisionEpisodeChange) && !conflictingSeason && seasonMetadataOnly(player.title, previous.player.title));
  const missingEpisode = sameMedia && (player.episodeNumber === null || previous.player.episodeNumber === null);
  const episodeChanged = Boolean(player.title) && player.episodeNumber !== previous.player.episodeNumber && !missingEpisode;
  const identityChanged = titleChanged || episodeChanged || revisionChanged;
  // Only an adjacent same-work episode is safe to follow across a native revision change.
  const continuityLost = (episodeChanged || revisionChanged) && !(episodeChanged && player.mediaRevision === previous.player.mediaRevision + 1);
  const bindingChanged = titleChanged || continuityLost;
  return {
    player,
    identityEpoch: previous.identityEpoch + Number(identityChanged),
    bindingEpoch: previous.bindingEpoch + Number(bindingChanged),
    knownSeason: identityChanged ? currentSeason : currentSeason ?? previous.knownSeason,
    previousBindingSeason: identityChanged ? bindingChanged ? null : previous.knownSeason : previous.previousBindingSeason,
  };
}
