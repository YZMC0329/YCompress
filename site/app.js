(() => {
  'use strict';

  document.documentElement.classList.add('js');

  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
  const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');

  /* ============================== 主题切换 ============================== */
  const THEME_KEY = 'yc-theme';
  const root = document.documentElement;
  const themeToggle = $('#themeToggle');
  const metaTheme = $('meta[name="theme-color"]');

  function applyTheme(theme) {
    const next = theme === 'light' ? 'light' : 'dark';
    root.dataset.theme = next;
    if (metaTheme) metaTheme.setAttribute('content', next === 'light' ? '#f3f6fc' : '#081221');
    if (themeToggle) {
      themeToggle.setAttribute('aria-label', next === 'light' ? '切换深色主题' : '切换浅色主题');
      themeToggle.setAttribute('title', next === 'light' ? '切换深色主题' : '切换浅色主题');
    }
  }

  try {
    const saved = localStorage.getItem(THEME_KEY);
    applyTheme(saved === 'light' ? 'light' : 'dark');
  } catch {
    applyTheme('dark');
  }

  if (themeToggle) {
    themeToggle.addEventListener('click', () => {
      const next = root.dataset.theme === 'light' ? 'dark' : 'light';
      applyTheme(next);
      try { localStorage.setItem(THEME_KEY, next); } catch {}
      if (heroCanvas) drawHeroFrame(performance.now(), next);
    });
  }

  /* ============================== 头部导航 ============================== */
  const header = $('#siteHeader');
  const navToggle = $('#navToggle');
  const mainNav = $('#mainNav');

  function setNavOpen(open) {
    if (!header || !navToggle) return;
    header.classList.toggle('nav-open', open);
    navToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    navToggle.setAttribute('aria-label', open ? '关闭导航菜单' : '打开导航菜单');
    const use = navToggle.querySelector('use');
    if (use) use.setAttribute('href', open ? '#i-close' : '#i-menu');
  }

  if (navToggle) {
    navToggle.addEventListener('click', (e) => {
      e.stopPropagation();
      setNavOpen(!header.classList.contains('nav-open'));
    });
  }
  if (mainNav) {
    mainNav.addEventListener('click', (e) => {
      if (e.target.closest('a')) setNavOpen(false);
    });
  }
  document.addEventListener('click', (e) => {
    if (header && header.classList.contains('nav-open') && !header.contains(e.target)) setNavOpen(false);
  });
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && header && header.classList.contains('nav-open')) setNavOpen(false);
  });

  const navLinks = $$('#mainNav a');
  const spySections = navLinks
    .map((a) => ({ link: a, id: (a.getAttribute('href') || '').replace('#', '') }))
    .map((item) => ({ ...item, el: document.getElementById(item.id) }))
    .filter((item) => item.el);

  let ticking = false;
  function onScroll() {
    if (ticking) return;
    ticking = true;
    window.requestAnimationFrame(() => {
      ticking = false;
      if (header) header.classList.toggle('scrolled', window.scrollY > 8);
      const marker = window.scrollY + 140;
      let current = '';
      for (const item of spySections) {
        if (item.el.offsetTop <= marker) current = item.id;
      }
      for (const item of spySections) item.link.classList.toggle('active', item.id === current);
      if (heroParticles.length && !reducedMotion.matches) heroVisible = window.scrollY < heroSectionHeight + 120;
    });
    if (heroVisible && !rafId && heroCanvas && !reducedMotion.matches) startHeroAnimation();
  }
  /* ============================== 滚动显现 ============================== */
  const revealEls = $$('.reveal');
  if ('IntersectionObserver' in window && !reducedMotion.matches) {
    const io = new IntersectionObserver((entries) => {
      for (const entry of entries) {
        if (entry.isIntersecting) {
          entry.target.classList.add('in');
          io.unobserve(entry.target);
        }
      }
    }, { threshold: 0.12, rootMargin: '0px 0px -36px 0px' });
    revealEls.forEach((el) => io.observe(el));
  } else {
    revealEls.forEach((el) => el.classList.add('in'));
  }

  /* ============================== 复制按钮与 Toast ============================== */
  const toast = $('#toast');
  let toastTimer = null;
  function showToast(message) {
    if (!toast) return;
    toast.textContent = message;
    toast.classList.add('show');
    window.clearTimeout(toastTimer);
    toastTimer = window.setTimeout(() => toast.classList.remove('show'), 2200);
  }

  function fallbackCopy(text) {
    const ta = document.createElement('textarea');
    ta.value = text;
    ta.setAttribute('readonly', '');
    ta.setAttribute('aria-hidden', 'true');
    ta.style.cssText = 'position:fixed;top:0;left:-9999px;width:1px;height:1px;opacity:0;font-size:16px;';
    document.body.appendChild(ta);
    ta.focus();
    ta.select();
    ta.setSelectionRange(0, text.length);
    let ok = false;
    try { ok = document.execCommand('copy'); } catch { ok = false; }
    ta.remove();
    return ok;
  }

  async function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      try { await navigator.clipboard.writeText(text); return true; } catch {}
    }
    return fallbackCopy(text);
  }

  $$('.copy-btn').forEach((btn) => {
    const original = btn.textContent;
    btn.addEventListener('click', async () => {
      const text = btn.getAttribute('data-copy') || '';
      const label = btn.getAttribute('data-label') || '内容';
      if (!text) return;
      const ok = await copyText(text);
      if (ok) {
        btn.textContent = '已复制';
        showToast(`已复制${label}`);
      } else {
        showToast('复制失败，请手动选择文本复制');
      }
      window.setTimeout(() => { btn.textContent = original; }, 1600);
    });
  });

  /* ============================== 截图灯箱 ============================== */
  const lightbox = $('#lightbox');
  const lightboxImg = $('#lightboxImg');
  const lightboxTitle = $('#lightboxTitle');
  const lightboxDesc = $('#lightboxDesc');
  const lightboxClose = $('#lightboxClose');

  function openLightbox(src, title, desc, alt) {
    if (!lightbox || typeof lightbox.showModal !== 'function') {
      window.open(src, '_blank', 'noopener');
      return;
    }
    lightboxImg.src = src;
    lightboxImg.alt = alt || title || '界面大图';
    lightboxTitle.textContent = title || '';
    lightboxDesc.textContent = desc || '';
    lightbox.showModal();
  }

  if (lightbox) {
    $$('.shot').forEach((btn) => {
      btn.addEventListener('click', () => {
        const img = btn.querySelector('img');
        openLightbox(
          btn.getAttribute('data-full') || '',
          btn.getAttribute('data-title') || '',
          btn.getAttribute('data-desc') || '',
          img ? img.alt : ''
        );
      });
    });
    if (lightboxClose) lightboxClose.addEventListener('click', () => lightbox.close());
    lightbox.addEventListener('click', (e) => {
      if (e.target === lightbox) lightbox.close();
    });
  }

  /* ============================== Hero 粒子背景 ============================== */
  const heroCanvas = $('#heroCanvas');
  const heroSection = $('#top');
  const heroCtx = heroCanvas ? heroCanvas.getContext('2d') : null;
  let heroW = 0, heroH = 0, heroDpr = 1;
  let heroParticles = [];
  let rafId = null;
  let heroVisible = true;
  let heroSectionHeight = 700;
  let heroLast = 0;

  function buildHeroParticles() {
    let seed = 20261226;
    const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
    const count = Math.max(28, Math.min(64, Math.round(heroW / 21)));
    heroParticles = [];
    for (let i = 0; i < count; i++) {
      heroParticles.push({
        x: rnd() * heroW, y: rnd() * heroH, r: 0.8 + rnd() * 1.9, vy: 4 + rnd() * 10,
        drift: 10 + rnd() * 24, phase: rnd() * Math.PI * 2, tw: 0.5 + rnd() * 1.4,
        a: 0.12 + rnd() * 0.3, teal: rnd() > 0.72, big: rnd() > 0.88, vx: (rnd() - 0.5) * 6
      });
    }
  }

  function setupHeroCanvas() {
    if (!heroCanvas || !heroCtx) return;
    const host = heroCanvas.parentElement;
    if (!host) return;
    const rect = host.getBoundingClientRect();
    heroW = Math.max(1, rect.width);
    heroH = Math.max(1, rect.height);
    heroDpr = Math.min(window.devicePixelRatio || 1, 2);
    heroCanvas.width = Math.round(heroW * heroDpr);
    heroCanvas.height = Math.round(heroH * heroDpr);
    heroCtx.setTransform(heroDpr, 0, 0, heroDpr, 0, 0);
    buildHeroParticles();
    if (heroSection) heroSectionHeight = heroSection.offsetHeight || 700;
  }

  function drawHeroFrame(now, theme) {
    if (!heroCtx || !heroW || !heroH) return;
    const light = theme === 'light' || root.dataset.theme === 'light';
    heroCtx.clearRect(0, 0, heroW, heroH);
    for (const p of heroParticles) {
      const twinkle = 0.6 + 0.4 * Math.sin(now * 0.001 * p.tw + p.phase);
      const alpha = Math.max(0, p.a * twinkle * (light ? 0.55 : 1));
      if (alpha <= 0.01) continue;
      if (p.big) {
        heroCtx.beginPath();
        heroCtx.fillStyle = p.teal
          ? `rgba(34,211,238,${(alpha * 0.14).toFixed(3)})`
          : `rgba(96,165,250,${(alpha * 0.16).toFixed(3)})`;
        heroCtx.arc(p.x, p.y, p.r * 6.5, 0, Math.PI * 2);
        heroCtx.fill();
      }
      heroCtx.beginPath();
      heroCtx.fillStyle = p.teal
        ? `rgba(103,232,249,${alpha.toFixed(3)})`
        : `rgba(147,197,253,${alpha.toFixed(3)})`;
      heroCtx.arc(p.x, p.y, p.big ? p.r * 1.6 : p.r, 0, Math.PI * 2);
      heroCtx.fill();
    }
  }

  function tickHero(now) {
    if (!heroCanvas || !heroCtx) return;
    if (!heroLast) heroLast = now;
    const dt = Math.min(64, now - heroLast) / 1000;
    heroLast = now;
    for (const p of heroParticles) {
      p.y -= p.vy * dt;
      p.x += (p.vx + Math.sin(now * 0.00035 + p.phase) * 4) * dt;
      if (p.y < -12) { p.y = heroH + 10; p.x = Math.random() * heroW; }
      if (p.x < -12) p.x = heroW + 10;
      if (p.x > heroW + 12) p.x = -10;
    }
    drawHeroFrame(now);
    if (heroVisible && !reducedMotion.matches) {
      rafId = window.requestAnimationFrame(tickHero);
    } else {
      rafId = null;
    }
  }

  function startHeroAnimation() {
    if (!heroCanvas || !heroCtx || rafId || reducedMotion.matches) return;
    heroLast = 0;
    rafId = window.requestAnimationFrame(tickHero);
  }

  if (heroCanvas && heroCtx) {
    setupHeroCanvas();
    if (reducedMotion.matches) {
      drawHeroFrame(0);
    } else {
      startHeroAnimation();
    }
    if ('IntersectionObserver' in window && heroSection) {
      const heroIO = new IntersectionObserver((entries) => {
        heroVisible = entries[0].isIntersecting;
        if (heroVisible) startHeroAnimation();
      }, { rootMargin: '80px 0px 0px 0px' });
      heroIO.observe(heroSection);
    }
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) {
        if (rafId) { window.cancelAnimationFrame(rafId); rafId = null; }
      } else if (heroVisible) {
        startHeroAnimation();
      }
    });
    if (reducedMotion.addEventListener) {
      reducedMotion.addEventListener('change', () => {
        if (reducedMotion.matches) {
          if (rafId) { window.cancelAnimationFrame(rafId); rafId = null; }
          drawHeroFrame(0);
        } else {
          startHeroAnimation();
        }
      });
    }
  }

  // 初始化滚动监听（依赖 Hero 状态变量，因此放在最后）
  window.addEventListener('scroll', onScroll, { passive: true });
  window.addEventListener('resize', () => {
    setupHeroCanvas();
    onScroll();
  }, { passive: true });
  onScroll();
})();
