import { useEffect, useRef, useState } from 'react';
import { request } from '../bridge';
import { defaultEpisode, episodeLabel, isPlayerEpisode, pickEpisode } from '../episode-picker';
import { seasonMetadataOnly, type PlayerObservation } from '../player-observation';
import type { Anime, Episode } from '../protocol';
import type { AutomaticMatchStatus } from '../automatic-match';
import { sourceMatchesKnownSeason } from '../season-identity';

export function SourcePanel({ apiBase, connected, playback, getPlayback, onLoaded, automaticMatching = false, automaticStatus, active = true }: { apiBase: string; connected: boolean; playback: PlayerObservation; getPlayback(): PlayerObservation; onLoaded(count: number): void; automaticMatching?: boolean; automaticStatus?: AutomaticMatchStatus; active?: boolean }) {
  const { player, identityEpoch } = playback;
  const base = apiBase;
  const [keyword, setKeyword] = useState(''), [results, setResults] = useState<Anime[]>([]), [episodes, setEpisodes] = useState<Episode[]>([]);
  const [animeId, setAnimeId] = useState(''), [episodeId, setEpisodeId] = useState('');
  const [busy, setBusy] = useState(''), [error, setError] = useState(''), [notice, setNotice] = useState('先找到正在看的作品，再选择正确来源。');
  const [followPlayer, setFollowPlayer] = useState(true);
  const version = useRef(0);
  const searchedTitle = useRef('');
  const seasonRefined = useRef(false);
  useEffect(() => { if (active && !keyword && player.title) setKeyword(player.title); }, [active, player.title]);
  const boundTitle = useRef(''), observedMedia = useRef(playback);
  const isCurrent = (current: number, epoch: number) => current === version.current && epoch === getPlayback().identityEpoch;
  useEffect(() => {
    version.current++; boundTitle.current = ''; searchedTitle.current = ''; setAnimeId(''); setResults([]); setEpisodes([]); setEpisodeId(''); setBusy(''); setError('');
  }, [apiBase]);
  useEffect(() => {
    if (identityEpoch === observedMedia.current.identityEpoch) {
      const previousTitle = observedMedia.current.player.title.trim(), nextTitle = player.title.trim();
      const source = results.find(anime => String(anime.animeId) === animeId);
      if (boundTitle.current && (!source || !sourceMatchesKnownSeason(source.animeTitle, playback.knownSeason))) {
        boundTitle.current = '';
        if (source) setNotice('播放器季数与当前弹幕来源不一致，请核对来源。');
      }
      if (player.mediaRevision > 0 && player.mediaRevision === observedMedia.current.player.mediaRevision && seasonMetadataOnly(previousTitle, nextTitle)) {
        if (searchedTitle.current === previousTitle) searchedTitle.current = nextTitle;
        if (boundTitle.current === previousTitle) {
          if (source && sourceMatchesKnownSeason(source.animeTitle, playback.knownSeason)) boundTitle.current = nextTitle;
          else { boundTitle.current = ''; if (source) setNotice('播放器季数与当前弹幕来源不一致，请核对来源。'); }
        }
      }
      observedMedia.current = playback;
      return;
    }
    const hadMedia = Boolean(observedMedia.current.player.title.trim());
    const previousTitle = observedMedia.current.player.title.trim();
    const nextTitle = player.title.trim();
    const changedContext = playback.bindingEpoch !== observedMedia.current.bindingEpoch || identityEpoch !== observedMedia.current.identityEpoch + 1 ||
      (previousTitle !== nextTitle && !seasonMetadataOnly(previousTitle, nextTitle));
    const source = results.find(anime => String(anime.animeId) === animeId);
    if (boundTitle.current && (!source || !sourceMatchesKnownSeason(source.animeTitle, playback.previousBindingSeason) ||
      !sourceMatchesKnownSeason(source.animeTitle, playback.knownSeason))) boundTitle.current = '';
    observedMedia.current = playback;
    version.current++; setBusy(''); setError('');
    if (changedContext || seasonRefined.current) {
      seasonRefined.current = false;
      boundTitle.current = ''; searchedTitle.current = ''; setResults([]); setAnimeId(''); setEpisodes([]); setEpisodeId('');
      setKeyword(current => !current || current === previousTitle ? player.title : current);
      setNotice(player.title ? '播放器已切换作品或重新识别，请重新匹配弹幕来源。' : '播放器信息暂不可用，请在恢复后重新选择来源。');
      return;
    }
    if (searchedTitle.current === previousTitle && seasonMetadataOnly(previousTitle, nextTitle)) searchedTitle.current = nextTitle;
    if (!player.title) { setNotice('播放器信息暂不可用，请在恢复后核对分集；也可手动选择来源。'); return; }
    if (!boundTitle.current) { setNotice(hadMedia ? '播放器已切换，原弹幕已清除，请重新选择并加载。' : '已识别播放器，请核对当前分集并加载弹幕；先前下载不会自动沿用。'); return; }
    if (boundTitle.current !== player.title.trim()) {
      if (seasonMetadataOnly(boundTitle.current, nextTitle)) boundTitle.current = nextTitle;
      else { boundTitle.current = ''; setEpisodes([]); setEpisodeId(''); setNotice('播放器已切换作品，请重新匹配弹幕来源。'); return; }
    }
    if (!followPlayer) { setNotice(hadMedia ? '播放器已换集，自动跟随已关闭，请手动选择并加载。' : '播放器信息已恢复，自动跟随已关闭，请手动选择并加载。'); return; }
    const chosen = pickEpisode(episodes, player.episodeNumber);
    if (chosen) { setEpisodeId(String(chosen.episodeId)); void loadComments(String(chosen.episodeId), true); }
    else { setEpisodeId(''); setNotice('当前来源没有这一集，请选择其他来源。'); }
  }, [identityEpoch, followPlayer, player.title, player.episodeNumber, player.mediaRevision, playback.knownSeason, results, animeId]);
  async function loadComments(id: string, automatic = false) {
    const observed = getPlayback();
    if (identityEpoch !== observed.identityEpoch) return;
    const source = results.find(anime => String(anime.animeId) === animeId);
    if (automatic && (!source || !sourceMatchesKnownSeason(source.animeTitle, observed.previousBindingSeason) ||
      !sourceMatchesKnownSeason(source.animeTitle, observed.knownSeason))) {
      boundTitle.current = ''; setNotice('播放器季数与当前弹幕来源不一致，请核对来源。'); return;
    }
    const current = ++version.current, media = identityEpoch; setBusy('正在下载弹幕…'); setError('');
    try {
      const result = await request('comments', { apiBase: base, value: id, expectedMediaRevision: player.mediaRevision, sourceTitle: source?.animeTitle || '手动选择的来源', ...(automatic ? { automaticFollow: true as const } : {}) });
      if (!isCurrent(current, media)) return;
      const currentPlayback = getPlayback(), latest = currentPlayback.player, title = latest.title.trim(), episode = latest.episodeNumber ?? player.episodeNumber;
      const matchesSearch = searchedTitle.current === title || seasonMetadataOnly(searchedTitle.current, title);
      const seasonMatches = source ? sourceMatchesKnownSeason(source.animeTitle, currentPlayback.knownSeason) : false;
      boundTitle.current = !seasonRefined.current && title && matchesSearch && seasonMatches && episodes.some(e => String(e.episodeId) === id && isPlayerEpisode(e, episode)) ? title : '';
      onLoaded(result.count); setNotice(source && !seasonMatches ? '播放器季数与当前弹幕来源不一致，请核对来源。' : result.count ? title ? `已载入 ${result.count.toLocaleString()} 条弹幕，请留意播放器同步状态。` : `已下载 ${result.count.toLocaleString()} 条弹幕。打开视频后，请核对分集并重新载入。` : '这个来源没有弹幕，可切换其他版本。');
    } catch (e) { if (isCurrent(current, media)) setError(e instanceof Error ? e.message : '加载失败。'); }
    finally { if (isCurrent(current, media)) setBusy(''); }
  }
  async function loadEpisodes(id: string) {
    if (identityEpoch !== getPlayback().identityEpoch) return;
    boundTitle.current = '';
    const current = ++version.current, media = identityEpoch; setBusy('正在读取分集…'); setError(''); setEpisodes([]); setEpisodeId('');
    try {
      const result = await request('episodes', { apiBase: base, value: id });
      if (!isCurrent(current, media)) return;
      const list = result.bangumi?.episodes ?? []; setEpisodes(list);
      const latest = getPlayback().player, title = latest.title.trim(), episode = latest.episodeNumber ?? player.episodeNumber;
      const matchesPlayer = Boolean(title) && (searchedTitle.current === title || seasonMetadataOnly(searchedTitle.current, title)) && (episode ?? 0) > 0;
      const matching = matchesPlayer ? list.filter(e => isPlayerEpisode(e, episode)) : [];
      const chosen = seasonRefined.current && matching.length !== 1 ? undefined : matchesPlayer ? matching[0] : defaultEpisode(list);
      setEpisodeId(chosen ? String(chosen.episodeId) : '');
      setNotice(matchesPlayer && list.length && !matching.length ? `当前来源没有第 ${episode} 集，请换源或手动选择。` : list.length ? `找到 ${list.length} 个分集，请选择当前播放的一集。` : '该来源没有可用分集。');
    } catch (e) { if (isCurrent(current, media)) setError(e instanceof Error ? e.message : '读取失败。'); }
    finally { if (isCurrent(current, media)) setBusy(''); }
  }
  async function search(title = keyword, fromPlayer = false) {
    if (identityEpoch !== getPlayback().identityEpoch) return;
    if (!title.trim()) { setError('请输入片名，或从播放器读取。'); return; }
    searchedTitle.current = title.trim();
    seasonRefined.current = false;
    boundTitle.current = '';
    const current = ++version.current, media = identityEpoch; setBusy('正在寻找弹幕来源…'); setError(''); setResults([]); setEpisodes([]); setAnimeId(''); setEpisodeId('');
    try {
      const response = await request('search', { apiBase: base, value: title.trim(), ...(fromPlayer ? { expectedMediaRevision: player.mediaRevision } : {}) });
      if (!isCurrent(current, media)) return;
      seasonRefined.current = response.seasonRefined === true;
      const list = response.animes ?? []; setResults(list);
      if (list.length) { setAnimeId(String(list[0].animeId)); setNotice(`找到 ${list.length} 个匹配，选对年份和来源，弹幕才对味。`); }
      else setNotice('暂时没有找到，试试作品原名或去掉年份。');
      if (list.length === 1) { await loadEpisodes(String(list[0].animeId)); }
    } catch (e) { if (isCurrent(current, media)) setError(e instanceof Error ? e.message : '搜索失败。'); }
    finally { if (isCurrent(current, media)) setBusy(''); }
  }
  return <aside className="source-panel" aria-labelledby="source-heading">
    <h2 id="source-heading" className="sr-only">手动搜索弹幕</h2>
    {automaticMatching && <p className="muted">自动匹配最多尝试三轮；需要时在这里选源。</p>}
    <form onSubmit={e => { e.preventDefault(); void search(); }}>
      <label className="field-label" htmlFor="keyword">正在看什么？</label>
      <div className="search-box"><input id="keyword" value={keyword} placeholder="输入片名或剧集名称" onChange={e => setKeyword(e.target.value)} /><button disabled={!connected || Boolean(busy)} aria-label="搜索弹幕来源" type="submit">↗</button></div>
      <button type="button" className="text-button detect-button" disabled={!connected || !player.title || Boolean(busy)} onClick={() => { setKeyword(player.title); void search(player.title, true); }}>↳ 使用播放器片名</button>
    </form>
    <div className="source-results" aria-busy={Boolean(busy)}>
      <div className="list-heading"><span>匹配作品</span><span>{results.length ? `${results.length} 个来源` : '等待搜索'}</span></div>
      {!results.length && <div className="empty-source"><p>输入片名，搜索可用的弹幕来源。</p></div>}
      <div className="result-list">{results.map(anime => <button key={anime.animeId} className={`result-item ${animeId === String(anime.animeId) ? 'selected' : ''}`} disabled={Boolean(busy)} onClick={() => { boundTitle.current = ''; setAnimeId(String(anime.animeId)); setEpisodes([]); setEpisodeId(''); }}>
        <span className="selection-dot" /><span>{anime.animeTitle}</span>
      </button>)}</div>
      {results.length > 0 && <button className="secondary full" disabled={!animeId || Boolean(busy)} onClick={() => void loadEpisodes(animeId)}>载入分集 <span>→</span></button>}
    </div>
    {episodes.length > 0 && <div className="episodes"><label htmlFor="episode">当前分集</label><select id="episode" value={episodeId} onChange={e => setEpisodeId(e.target.value)}><option value="" disabled>请选择当前播放分集</option>{episodes.map(e => <option key={e.episodeId} value={String(e.episodeId)}>{episodeLabel(e)}</option>)}</select><button className="primary full" disabled={!episodeId || Boolean(busy)} onClick={() => void loadComments(episodeId)}>加载这一集的弹幕</button></div>}
    {!automaticMatching && <label className="toggle-row"><span>跟随播放器换集<small>载入匹配分集后，沿用同一来源</small></span><input type="checkbox" role="switch" checked={followPlayer} onChange={e => setFollowPlayer(e.target.checked)} /></label>}
    <p className={`source-notice ${error || automaticStatus?.state === 'failed' ? 'error' : ''}`} role={error ? 'alert' : 'status'}>{error || busy || (automaticStatus?.state !== 'manual' ? automaticStatus?.message : '') || notice}{!error && !busy && automaticStatus?.state === 'loaded' && automaticStatus.sourceTitle && <small>来源：{automaticStatus.sourceTitle}</small>}</p>
    {busy && <button className="text-button" onClick={() => { version.current++; setBusy(''); setNotice('已取消当前请求。'); void request('cancel').catch(e => setError(e.message)); }}>取消当前请求</button>}
  </aside>;
}
