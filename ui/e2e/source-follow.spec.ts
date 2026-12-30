import { test, expect, type Page } from '@playwright/test';
import { emptyPlayer } from '../src/model';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(initialPlayer => {
    const callbacks: ((event: { data: unknown }) => void)[] = [];
    const initial = { areaFraction: .5, fontSize: 28, scaleWithWindow: true, speedMultiplier: 1, opacity: .85, outlineWidth: 1, shadowStrength: .45, density: 60, rolling: true, top: true, bottom: true, dedupe: true, keywords: '', offsetMs: 0, enabled: true };
    let media: { title: string; episodeNumber: number | null; syncMode: string; state: string; positionMs: number } = { title: '测试作品', episodeNumber: 1, syncMode: 'automatic', state: 'paused', positionMs: 10000 };
    let episodes = [{ episodeId: 10, episodeNumber: 1 }, { episodeId: 20, episodeNumber: 2 }];
    let sources = [{ animeId: 1, animeTitle: '匹配来源' }];
    let count = 0, hold = false, pending = '', sequence = 0, mediaRevision = 0, loadedCount = 0;
    const emit = (data: unknown) => callbacks.forEach(callback => callback({ data }));
    const emitState = (sameMedia = false) => {
      sequence++; if (!sameMedia) mediaRevision++;
      emit({ type: 'state', sequence, data: { player: { ...initialPlayer, ...media,
        sequence, mediaRevision, sampleMonotonicMs: 1000, positionResolutionMs: 200, source: 'fixture' }, commentCount: sameMedia ? loadedCount : 0 } });
    };
    window.addEventListener('fixture-media', event => { media = (event as CustomEvent<typeof media>).detail; emitState(); });
    window.addEventListener('fixture-metadata', event => { media = { ...media, ...(event as CustomEvent<Partial<typeof media>>).detail }; emitState(true); });
    window.addEventListener('fixture-episodes', event => { episodes = (event as CustomEvent<typeof episodes>).detail; });
    window.addEventListener('fixture-sources', event => { sources = (event as CustomEvent<typeof sources>).detail; });
    window.addEventListener('fixture-hidden-switch', event => {
      media = { ...media, episodeNumber: (event as CustomEvent<number>).detail };
      sequence++; mediaRevision++; emitState();
    });
    window.addEventListener('fixture-hold', () => { hold = true; });
    window.addEventListener('fixture-unhold', () => { hold = false; });
    window.addEventListener('fixture-finish', () => { emit({ type: 'response', id: pending, ok: true, data: { count: 999 } }); });
    Object.defineProperty(window, 'chrome', { configurable: true, value: { webview: {
      addEventListener: (_: string, callback: (event: { data: unknown }) => void) => callbacks.push(callback),
      postMessage: (msg: { id: string; type: string; payload?: { value?: string; apiBase?: string; expectedMediaRevision?: number; automaticFollow?: true } }) => {
        if (msg.type === 'comments') {
          document.documentElement.dataset.comments = String(++count);
          document.documentElement.dataset.commentEpisode = msg.payload?.value;
          document.documentElement.dataset.commentRevision = String(msg.payload?.expectedMediaRevision);
          document.documentElement.dataset.automaticFollow = String(msg.payload?.automaticFollow === true);
          if (hold) { pending = msg.id; return; }
          loadedCount = 17;
        }
        const data = msg.type === 'hello' ? { protocolVersion: 1, capabilities: ['media-context-v1', 'api-persistence-v1'], apiBase: 'http://fixture.invalid/token', apiSaved: true, apiNotice: '', settings: initial, settingsRevision: 0, stateSequence: sequence }
          : msg.type === 'search' ? { animes: sources }
          : msg.type === 'episodes' ? { bangumi: { episodes } }
          : msg.type === 'comments' ? { count: 17 } : msg.type === 'save-api' ? { apiBase: msg.payload?.apiBase, saved: true } : initial;
        setTimeout(() => { emit({ type: 'response', id: msg.id, ok: true, data }); if (msg.type === 'hello') emitState(); }, 10);
      },
    } } });
  }, emptyPlayer);
  await page.goto('/');
  await expect(page.getByText('桌面宿主已连接')).toBeVisible();
  await page.getByRole('button', { name: '手动搜索 / 换源', exact: true }).click();
});

async function selectAndLoad(page: Page) {
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await expect(page.locator('html')).toHaveAttribute('data-automatic-follow', 'false');
}
async function media(page: Page, episodeNumber: number, title = '测试作品') {
  await page.evaluate(({ episodeNumber, title }) => window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title, episodeNumber, syncMode: 'automatic', state: 'paused', positionMs: 10000 } })), { episodeNumber, title });
}

test('season metadata and a briefly missing episode preserve the manual source for the same revision', async ({ page }) => {
  await selectAndLoad(page);
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季', episodeNumber: null } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toBeVisible();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品', episodeNumber: 1 } })));
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toBeVisible();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a manually bound source follows the next episode after the season is refined', async ({ page }) => {
  await selectAndLoad(page);
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
  await expect(page.getByLabel('当前分集')).toHaveValue('20');
});

test('a bound source survives temporary loss of the refined season before the next episode', async ({ page }) => {
  await selectAndLoad(page);
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } })));
  await expect(page.locator('.playback-title strong')).toHaveText('测试作品');
  await media(page, 2, '测试作品');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('a compatible source follows when the next episode arrives without the prior season suffix', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第一季' }] })));
  await selectAndLoad(page);
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('a newly known next-episode season blocks automatic requests to a conflicting source', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] })));
  await selectAndLoad(page);
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a newly known next-episode season permits a matching bound source', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第一季' }] })));
  await selectAndLoad(page);
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('a newly known next-episode season permits an unmarked user-bound source', async ({ page }) => {
  await selectAndLoad(page);
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('a real season change never follows the previously bound source', async ({ page }) => {
  await selectAndLoad(page);
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品 第2季');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toHaveCount(0);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a source explicitly marked as another season does not follow after season refinement', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] })));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a source explicitly marked as another season is never bound when the season is already known', async ({ page }) => {
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
  });
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a known conflicting source cannot rebind while the player season is temporarily unavailable', async ({ page }) => {
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
  });
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } })));
  await expect(page.locator('.playback-title strong')).toHaveText('测试作品');
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await media(page, 2, '测试作品');
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
});

test('a conflicting request finishing during missing season metadata cannot bind the source', async ({ page }) => {
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
  });
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.evaluate(() => window.dispatchEvent(new Event('fixture-hold')));
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } })));
  await expect(page.locator('.playback-title strong')).toHaveText('测试作品');
  await page.evaluate(() => { window.dispatchEvent(new Event('fixture-unhold')); window.dispatchEvent(new Event('fixture-finish')); });
  await expect(page.getByText('999 条弹幕已准备')).toBeVisible();
  await media(page, 2, '测试作品');
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a same-turn season refinement and loss revokes a conflicting bound source', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] })));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } }));
  });
  await expect(page.locator('.source-notice')).toContainText('季数与当前弹幕来源不一致');
  await media(page, 2, '测试作品');
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a conflicting source cannot follow when refinement and next episode arrive in one turn', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第二季' }] })));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } }));
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '测试作品', episodeNumber: 2, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
  });
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a compatible source still follows when refinement and next episode arrive in one turn', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-sources', { detail: [{ animeId: 1, animeTitle: '测试作品 第一季' }] })));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } }));
    window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品' } }));
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '测试作品', episodeNumber: 2, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
  });
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('multiple episode identities in one turn do not reuse a source across an unobserved switch', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-episodes', { detail: [
    { episodeId: 10, episodeNumber: 1 }, { episodeId: 20, episodeNumber: 2 }, { episodeId: 30, episodeNumber: 3 },
  ] })));
  await selectAndLoad(page);
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '测试作品', episodeNumber: 2, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '测试作品', episodeNumber: 3, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
  });
  await expect(page.locator('.source-notice')).toContainText('播放器已切换');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a manual search for another work never becomes bound through season refinement', async ({ page }) => {
  await page.getByLabel('正在看什么？').fill('另一个作品');
  await page.getByRole('button', { name: '搜索弹幕来源' }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.getByText('17 条弹幕已准备')).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('search results that were never loaded do not become bound after season refinement', async ({ page }) => {
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).not.toHaveAttribute('data-comments', /.+/);
});

test('season refinement while manual comments load still binds the correct source', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new Event('fixture-hold')));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-metadata', { detail: { title: '测试作品 第1季' } })));
  await expect(page.locator('.playback-title')).toContainText('测试作品 第1季');
  await page.evaluate(() => { window.dispatchEvent(new Event('fixture-unhold')); window.dispatchEvent(new Event('fixture-finish')); });
  await expect(page.getByText('999 条弹幕已准备')).toBeVisible();
  await media(page, 2, '测试作品 第1季');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
});

test('unbound source results cannot outlive a different media identity, but a new manual correction remains possible', async ({ page }) => {
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toBeVisible();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await media(page, 1, '另一部作品');
  await expect(page.locator('.playback-title')).toContainText('另一部作品');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '载入分集', exact: false })).toHaveCount(0);
  await expect(page.getByLabel('当前分集')).toHaveCount(0);
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toHaveCount(0);

  // A fresh user-directed search may intentionally use a title different from
  // the current player title; only results inherited from the old media are unsafe.
  await page.getByLabel('正在看什么？').fill('用户手动指定的其他名称');
  await page.getByRole('button', { name: '搜索弹幕来源' }).click();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await expect(page.locator('html')).toHaveAttribute('data-comment-revision', '2');
});

test('bound source results cannot outlive a different media identity', async ({ page }) => {
  await selectAndLoad(page);
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toBeVisible();
  await media(page, 1, '另一部作品');
  await expect(page.locator('.playback-title')).toContainText('另一部作品');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '载入分集', exact: false })).toHaveCount(0);
  await expect(page.getByLabel('当前分集')).toHaveCount(0);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('source results cannot outlive a temporary loss and return of the media identity', async ({ page }) => {
  await selectAndLoad(page);
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toBeVisible();
  await media(page, 0, '');
  await expect(page.locator('.playback-title')).toContainText('等待爆米花开始播放');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toHaveCount(0);
  await expect(page.getByLabel('当前分集')).toHaveCount(0);
  await media(page, 1);
  await expect(page.locator('.playback-title')).toContainText('测试作品');
  await expect(page.getByRole('button', { name: '匹配来源', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '载入分集', exact: false })).toHaveCount(0);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a same-work episode change automatically loads the matching bound episode', async ({ page }) => {
  await selectAndLoad(page);
  await media(page, 2);
  await expect(page.getByLabel('当前分集')).toHaveValue('20');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '20');
  await expect(page.locator('html')).toHaveAttribute('data-automatic-follow', 'true');
  await expect(page.locator('html')).toHaveAttribute('data-comment-revision', '2');
  await expect(page.locator('.mini-footer')).toContainText('17 条弹幕已准备');
});

test('disabling follow preserves manual control and explains that a reload is needed', async ({ page }) => {
  await selectAndLoad(page);
  await page.getByRole('switch', { name: /跟随播放器换集/ }).uncheck();
  await media(page, 2);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await expect(page.locator('.source-notice')).toContainText('自动跟随已关闭');
});

test('a provider entry before the first episode cannot stand in for episode 1', async ({ page }) => {
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('fixture-episodes', { detail: [
    { episodeId: 11, episodeTitle: '先导片' },
    { episodeId: 10, episodeNumber: 1, episodeTitle: '第1集' },
    { episodeId: 20, episodeNumber: 2, episodeTitle: '第2集' },
  ] })));
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await expect(page.locator('#episode option[value="11"]')).toHaveText('先导片');
  await expect(page.locator('#episode option[value="10"]')).toHaveText('1. 第1集');
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comment-episode', '10');
});

test('a missing episode is not silently replaced by the first episode', async ({ page }) => {
  await selectAndLoad(page); await media(page, 3);
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toBeDisabled();
  await expect(page.getByLabel('当前分集')).toHaveValue('');
  await page.getByRole('button', { name: '载入分集' }).click();
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toBeDisabled();
  await expect(page.locator('.source-notice')).toContainText('没有');
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a late download from a previous media cannot restore the cleared count', async ({ page }) => {
  await page.getByRole('button', { name: '使用播放器片名', exact: false }).click();
  await expect(page.getByLabel('当前分集')).toHaveValue('10');
  await page.evaluate(() => window.dispatchEvent(new Event('fixture-hold')));
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await media(page, 1, '另一部作品');
  await page.evaluate(() => window.dispatchEvent(new Event('fixture-finish')));
  await expect(page.locator('.match-status')).toBeEmpty();
  await expect(page.locator('.mini-footer')).not.toContainText('条弹幕已准备');
  await expect(page.locator('.source-notice')).toContainText('播放器');
});

test('manual other-work searches and saved API changes never auto-reuse the old source', async ({ page }) => {
  await selectAndLoad(page);
  await page.getByLabel('正在看什么？').fill('手动选择的另一作品');
  await page.getByRole('button', { name: '搜索弹幕来源' }).click();
  await page.getByRole('button', { name: '加载这一集的弹幕' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await media(page, 2);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await page.getByRole('button', { name: '返回设置', exact: true }).click();
  await page.getByLabel('API 地址', { exact: true }).fill('http://other-fixture.invalid/token');
  await page.getByRole('button', { name: '保存地址', exact: true }).click();
  await expect(page.getByRole('button', { name: '已保存', exact: true })).toBeDisabled();
  await media(page, 1);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '2');
  await page.getByRole('button', { name: '手动搜索 / 换源', exact: true }).click();
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toHaveCount(0);
});

test('a same-turn A-to-B-to-A switch cannot carry a bound source forward', async ({ page }) => {
  await selectAndLoad(page);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '另一部作品', episodeNumber: 1, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
    window.dispatchEvent(new CustomEvent('fixture-media', { detail: { title: '测试作品', episodeNumber: 1, syncMode: 'automatic', state: 'paused', positionMs: 10000 } }));
  });
  await expect(page.locator('.match-status')).toBeEmpty();
  await expect(page.locator('.mini-footer')).not.toContainText('条弹幕已准备');
  await media(page, 2);
  await expect(page.locator('.playback-strip')).toContainText('第 2 集');
  await page.waitForTimeout(300);
  await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
});

test('a native-cleared raw-title whitespace transition is not presented as loaded', async ({ page }) => {
  await selectAndLoad(page);
  await expect(page.locator('.source-notice')).toContainText('已载入');
  await media(page, 1, '测试作品 ');
  await expect(page.locator('.match-status')).toBeEmpty();
  await expect(page.locator('.mini-footer')).not.toContainText('条弹幕已准备');
  await expect(page.locator('.source-notice')).not.toContainText('已载入');
  await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toHaveCount(0);
});

for (const episode of [1, 2]) {
  test(`unobserved native media changes ending on episode ${episode} invalidate a bound source`, async ({ page }) => {
    await selectAndLoad(page);
    await page.evaluate(episode => window.dispatchEvent(new CustomEvent('fixture-hidden-switch', { detail: episode })), episode);
    await expect(page.locator('.match-status')).toBeEmpty();
    await expect(page.locator('.mini-footer')).not.toContainText('条弹幕已准备');
    await expect(page.locator('.source-notice')).not.toContainText('已载入');
    await expect(page.getByRole('button', { name: '加载这一集的弹幕' })).toHaveCount(0);
    await expect(page.locator('html')).toHaveAttribute('data-comments', '1');
  });
}
