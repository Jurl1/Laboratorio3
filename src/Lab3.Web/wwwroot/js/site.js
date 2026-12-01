// Lab3 — JS mínimo con fetch (PLAN.md §7). Sin dependencias además de Bootstrap.
(() => {
  "use strict";

  const token = document.querySelector('meta[name="request-verification-token"]')?.content ?? "";

  /** POST con el anti-forgery token en el header. */
  async function post(url, body) {
    const res = await fetch(url, {
      method: "POST",
      credentials: "same-origin",
      headers: {
        "RequestVerificationToken": token,
        ...(body ? { "Content-Type": "application/json" } : {}),
      },
      body: body ? JSON.stringify(body) : undefined,
    });
    // Sesión vencida: el servidor redirige al login.
    if (res.redirected && new URL(res.url).pathname.startsWith("/cuenta/login")) {
      window.location.href = res.url;
      throw new Error("login");
    }
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.json();
  }

  // ---------- Likes ----------
  document.addEventListener("click", async (e) => {
    const btn = e.target.closest("[data-like-review]");
    if (!btn || btn.disabled) return;
    btn.disabled = true;
    try {
      const data = await post(`/api/reviews/${btn.dataset.likeReview}/like`);
      btn.querySelector("[data-like-count]").textContent = data.count;
      btn.classList.toggle("btn-danger", data.liked);
      btn.classList.toggle("btn-outline-danger", !data.liked);
      btn.setAttribute("aria-pressed", String(data.liked));
    } catch (err) {
      if (err.message !== "login") alert("No se pudo registrar el like. Probá de nuevo.");
    } finally {
      btn.disabled = false;
    }
  });

  // ---------- Bookmarks ----------
  document.querySelectorAll("select[data-bookmark]").forEach((select) => {
    let previous = select.value;
    const feedback = select.parentElement.querySelector("[data-bookmark-feedback]");
    select.addEventListener("change", async () => {
      select.disabled = true;
      try {
        await post("/api/bookmarks", {
          tipo: select.dataset.tipo,
          tmdbId: Number(select.dataset.tmdbId),
          status: select.value || null,
        });
        previous = select.value;
        if (feedback) feedback.textContent = select.value ? "Guardado en tu watchlist ✓" : "Quitado de tu watchlist";
      } catch (err) {
        select.value = previous;
        if (err.message !== "login" && feedback) feedback.textContent = "No se pudo guardar.";
      } finally {
        select.disabled = false;
      }
    });
  });

  // ---------- Favoritos (PLAN-3): el form funciona sin JS; con JS se manda por fetch ----------
  document.addEventListener("submit", async (e) => {
    const form = e.target.closest("form[data-favorite-form]");
    if (!form) return;
    e.preventDefault();
    const btn = form.querySelector("[data-favorite-button]");
    if (btn.disabled) return;
    btn.disabled = true;
    try {
      const res = await fetch(form.action, {
        method: "POST",
        credentials: "same-origin",
        headers: { "RequestVerificationToken": token, "Accept": "application/json" },
      });
      if (res.redirected && new URL(res.url).pathname.startsWith("/cuenta/login")) {
        window.location.href = res.url;
        return;
      }
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || "No se pudo guardar el favorito. Probá de nuevo.");
      btn.classList.toggle("btn-danger", data.favorito);
      btn.classList.toggle("btn-outline-danger", !data.favorito);
      btn.setAttribute("aria-pressed", String(data.favorito));
      btn.querySelector("[data-favorite-icon]").textContent = data.favorito ? "♥" : "♡";
      btn.querySelector("[data-favorite-label]").textContent = data.favorito ? "En favoritos" : "Favorito";
    } catch (err) {
      alert(err.message);
    } finally {
      btn.disabled = false;
    }
  });

  // ---------- Búsqueda de actor con IA: el resultado se muestra dentro del popup ----------
  document.addEventListener("submit", async (e) => {
    const form = e.target.closest("#photo-search-modal form[data-photo-form]");
    if (!form) return;
    e.preventDefault();
    const box = form.closest(".modal-body").querySelector("[data-photo-result]");
    const button = form.querySelector("button[type=submit]");
    const label = button.innerHTML;
    button.disabled = true;
    button.innerHTML = '<span class="spinner-border spinner-border-sm me-2" aria-hidden="true"></span>Analizando la foto con Gemini…';
    try {
      const res = await fetch(form.action, {
        method: "POST",
        credentials: "same-origin",
        headers: { "RequestVerificationToken": token, "X-Lab3-Partial": "1" },
        body: new FormData(form),
      });
      if (res.redirected && new URL(res.url).pathname.startsWith("/cuenta/login")) {
        window.location.href = res.url;
        return;
      }
      box.innerHTML = res.ok
        ? await res.text()
        : res.status === 429
          ? '<div class="alert alert-warning mb-0">Esperá un minuto antes de buscar de nuevo.</div>'
          : '<div class="alert alert-warning mb-0">No se pudo hacer la búsqueda. Probá de nuevo.</div>';
      form.reset();
    } catch {
      box.innerHTML = '<div class="alert alert-warning mb-0">No se pudo hacer la búsqueda. Revisá tu conexión.</div>';
    } finally {
      button.disabled = false;
      button.innerHTML = label;
    }
  });

  // ---------- Spoilers ----------
  document.addEventListener("click", (e) => {
    const btn = e.target.closest("[data-spoiler-toggle]");
    if (!btn) return;
    btn.closest("[data-spoiler]").querySelector("[data-spoiler-body]").classList.remove("d-none");
    btn.remove();
  });

  // ---------- Pestaña Videos: se carga solo al abrirla (cuota de YouTube) ----------
  document.querySelectorAll("[data-videos-url]").forEach((tab) => {
    let loaded = false;
    tab.addEventListener("shown.bs.tab", async () => {
      if (loaded) return;
      loaded = true;
      const target = document.querySelector("[data-videos-target]");
      try {
        const res = await fetch(tab.dataset.videosUrl, { credentials: "same-origin" });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        // HTML generado por el servidor (Razor ya escapó los textos).
        target.innerHTML = await res.text();
      } catch {
        loaded = false;
        target.innerHTML = '<p class="text-body-secondary">No se pudieron cargar los videos.</p>';
      }
    });
  });

  // ---------- Miniatura de YouTube → reproductor youtube-nocookie ----------
  document.addEventListener("click", (e) => {
    const btn = e.target.closest("[data-yt-embed]");
    if (!btn) return;
    const id = btn.dataset.ytEmbed;
    if (!/^[\w-]{6,20}$/.test(id)) return;
    const iframe = document.createElement("iframe");
    iframe.src = `https://www.youtube-nocookie.com/embed/${id}?autoplay=1`;
    iframe.title = btn.getAttribute("aria-label") ?? "Video de YouTube";
    iframe.allow = "accelerometer; autoplay; encrypted-media; gyroscope; picture-in-picture; fullscreen";
    iframe.referrerPolicy = "strict-origin-when-cross-origin";
    iframe.allowFullscreen = true;
    btn.replaceWith(iframe);
  });

  // ---------- Confirmación antes de borrar ----------
  document.addEventListener("submit", (e) => {
    const msg = e.target.dataset?.confirm;
    if (msg && !confirm(msg)) e.preventDefault();
  });

  // ---------- Puntuar con un click (estrellas) ----------
  document.querySelectorAll("[data-quick-rating]").forEach((box) => {
    const row = box.querySelector(".star-row");
    const stars = [...box.querySelectorAll("button.star")];
    const label = box.querySelector("[data-quick-rating-label]");
    const clear = box.querySelector("[data-quick-rating-clear]");
    const error = box.querySelector("[data-quick-rating-error]");
    if (stars.length === 0) return; // sin login: son links al login
    let current = Number(box.dataset.current) || null;

    const paint = (value, cls) => stars.forEach((s) => s.classList.toggle(cls, Number(s.dataset.value) <= (value ?? 0)));
    const show = () => {
      paint(current, "on");
      label.textContent = current ? `${current}/10` : "sin puntuar";
      clear?.classList.toggle("d-none", !current);
    };

    stars.forEach((s) => {
      s.addEventListener("mouseenter", () => paint(Number(s.dataset.value), "hover"));
      s.addEventListener("focus", () => paint(Number(s.dataset.value), "hover"));
    });
    row.addEventListener("mouseleave", () => paint(0, "hover"));

    async function save(value) {
      row.classList.add("busy");
      error.textContent = "";
      try {
        const body = {
          tipo: box.dataset.tipo,
          tmdbId: Number(box.dataset.tmdbId),
          puntaje: value,
          temporada: box.dataset.season ? Number(box.dataset.season) : null,
          episodio: box.dataset.episode ? Number(box.dataset.episode) : null,
        };
        const res = await fetch("/api/puntaje", {
          method: "POST",
          credentials: "same-origin",
          headers: { "RequestVerificationToken": token, "Content-Type": "application/json" },
          body: JSON.stringify(body),
        });
        if (res.redirected) { window.location.href = res.url; return; }
        const data = await res.json().catch(() => ({}));
        if (!res.ok) { error.textContent = data.error ?? "No se pudo guardar."; return; }
        current = data.puntaje;
        show();
        const avg = document.querySelector("[data-community-average]");
        const count = document.querySelector("[data-community-count]");
        if (avg) avg.textContent = data.promedio != null ? data.promedio.toFixed(1).replace(".", ",") : "—";
        if (count) count.textContent = data.votos;
        const word = document.querySelector("[data-community-word]");
        if (word) word.textContent = data.votos === 1 ? "puntaje" : "puntajes";
      } catch {
        error.textContent = "No se pudo guardar. Probá de nuevo.";
      } finally {
        row.classList.remove("busy");
      }
    }

    stars.forEach((s) => s.addEventListener("click", () => save(Number(s.dataset.value))));
    clear?.addEventListener("click", () => save(null));
  });

  // ---------- Autocompletado del buscador (/api/sugerencias) ----------
  // Se arma con la API del DOM y textContent (nunca innerHTML): los títulos vienen de TMDB.
  document.querySelectorAll("input[data-suggest]").forEach((input) => {
    const wrap = document.createElement("div");
    wrap.className = "suggest-wrap";
    input.parentNode.insertBefore(wrap, input);
    wrap.appendChild(input);
    const list = document.createElement("ul");
    list.className = "suggest-list d-none";
    list.setAttribute("role", "listbox");
    list.id = `suggest-${Math.random().toString(36).slice(2)}`;
    wrap.appendChild(list);
    input.setAttribute("aria-controls", list.id);
    input.setAttribute("aria-autocomplete", "list");

    let timer = null;
    let active = -1;
    let lastQuery = "";
    let controller = null;

    const close = () => { list.classList.add("d-none"); list.replaceChildren(); active = -1; };
    const links = () => [...list.querySelectorAll("a")];
    const highlight = (i) => {
      const items = links();
      items.forEach((a, n) => a.classList.toggle("active", n === i));
      active = i;
      if (items[i]) items[i].scrollIntoView({ block: "nearest" });
    };

    function render(items, q) {
      list.replaceChildren();
      for (const it of items) {
        const li = document.createElement("li");
        const a = document.createElement("a");
        a.href = it.url;
        a.setAttribute("role", "option");
        if (it.img) {
          const img = document.createElement("img");
          img.src = it.img;
          img.alt = "";
          img.loading = "lazy";
          a.appendChild(img);
        } else {
          const ph = document.createElement("span");
          ph.className = "suggest-noimg";
          a.appendChild(ph);
        }
        const text = document.createElement("span");
        const label = document.createElement("span");
        label.className = "d-block";
        label.textContent = it.label;
        const sub = document.createElement("span");
        sub.className = "suggest-sub";
        sub.textContent = it.sub;
        text.append(label, sub);
        a.appendChild(text);
        li.appendChild(a);
        list.appendChild(li);
      }
      const li = document.createElement("li");
      const all = document.createElement("a");
      all.className = "suggest-all";
      all.href = `/buscar?q=${encodeURIComponent(q)}`;
      all.textContent = `Ver todos los resultados para “${q}”`;
      li.appendChild(all);
      list.appendChild(li);
      list.classList.remove("d-none");
      active = -1;
    }

    async function fetchSuggestions(q) {
      controller?.abort();
      controller = new AbortController();
      try {
        const res = await fetch(`/api/sugerencias?q=${encodeURIComponent(q)}`, { signal: controller.signal });
        if (!res.ok) return;
        const items = await res.json();
        if (input.value.trim() !== q) return; // el usuario siguió escribiendo
        if (items.length === 0) { close(); return; }
        render(items, q);
      } catch { /* abortado o sin red: no pasa nada */ }
    }

    input.addEventListener("input", () => {
      clearTimeout(timer);
      const q = input.value.trim();
      if (q.length < 2) { close(); lastQuery = ""; return; }
      if (q === lastQuery) return;
      timer = setTimeout(() => { lastQuery = q; fetchSuggestions(q); }, 250);
    });

    input.addEventListener("keydown", (e) => {
      const items = links();
      if (list.classList.contains("d-none") || items.length === 0) return;
      if (e.key === "ArrowDown") { e.preventDefault(); highlight(Math.min(active + 1, items.length - 1)); }
      else if (e.key === "ArrowUp") { e.preventDefault(); highlight(Math.max(active - 1, 0)); }
      else if (e.key === "Enter" && active >= 0) { e.preventDefault(); window.location.href = items[active].href; }
      else if (e.key === "Escape") { close(); }
    });

    document.addEventListener("click", (e) => { if (!wrap.contains(e.target)) close(); });
  });

  // ---------- Episodios vistos (✓ como en Jellyfin) ----------
  async function setWatched(tmdbId, season, episode, visto) {
    const res = await fetch("/api/visto", {
      method: "POST",
      credentials: "same-origin",
      headers: { "RequestVerificationToken": token, "Content-Type": "application/json" },
      body: JSON.stringify({ tmdbId, temporada: season, episodio: episode, visto }),
    });
    if (res.redirected) { window.location.href = res.url; throw new Error("login"); }
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return res.json();
  }

  function updateSeasonProgress(vistos, total) {
    const box = document.querySelector("[data-season-progress]");
    if (!box) return;
    box.querySelector("[data-watched-count]").textContent = vistos;
    const bar = box.querySelector("[data-watched-bar]");
    bar.className = bar.className.replace(/w-pct-\d+/, `w-pct-${Math.round((vistos * 100) / Math.max(total, 1) / 5) * 5}`);
    const all = box.querySelector("[data-watch-season]");
    if (all) {
      const done = vistos >= total;
      all.dataset.all = String(done);
      all.textContent = done ? "Desmarcar temporada" : "✓ Marcar temporada como vista";
    }
  }

  document.addEventListener("click", async (e) => {
    const btn = e.target.closest("[data-watch-toggle]");
    if (!btn || btn.classList.contains("busy")) return;
    e.preventDefault();
    const next = btn.getAttribute("aria-pressed") !== "true";
    btn.classList.add("busy");
    try {
      const data = await setWatched(Number(btn.dataset.tmdbId), Number(btn.dataset.season), Number(btn.dataset.episode), next);
      btn.setAttribute("aria-pressed", String(data.visto));
      btn.classList.toggle("on", data.visto);
      // Botón grande de la página del episodio.
      if (btn.classList.contains("watch-big")) {
        btn.classList.toggle("btn-success", data.visto);
        btn.classList.toggle("btn-outline-success", !data.visto);
        btn.querySelector("[data-watch-label]").textContent = data.visto ? "✓ Visto" : "Marcar como visto";
      } else {
        btn.title = data.visto ? "Visto: click para desmarcar" : "Marcar como visto";
        btn.closest(".episode-item")?.classList.toggle("is-watched", data.visto);
      }
      updateSeasonProgress(data.vistos, data.total);
    } catch (err) {
      if (err.message !== "login") alert("No se pudo guardar. Probá de nuevo.");
    } finally {
      btn.classList.remove("busy");
    }
  });

  document.addEventListener("click", async (e) => {
    const btn = e.target.closest("[data-watch-season]");
    if (!btn || btn.disabled) return;
    const marking = btn.dataset.all !== "true";
    if (!marking && !confirm("¿Desmarcar todos los episodios de la temporada?")) return;
    btn.disabled = true;
    try {
      await setWatched(Number(btn.dataset.tmdbId), Number(btn.dataset.season), null, marking);
      window.location.reload(); // la temporada puede tener muchas páginas: se recarga
    } catch (err) {
      if (err.message !== "login") alert("No se pudo guardar. Probá de nuevo.");
      btn.disabled = false;
    }
  });

  // ---------- Selects que navegan (temporada, orden de episodios, parte) ----------
  document.querySelectorAll("select[data-nav-select]").forEach((select) => {
    select.addEventListener("change", () => {
      // Solo URLs del propio sitio.
      if (select.value.startsWith("/")) window.location.href = select.value;
    });
  });

  // ---------- Links que abren una pestaña ("Ver todas las reviews") ----------
  document.addEventListener("click", (e) => {
    const link = e.target.closest("[data-show-tab]");
    if (!link || !window.bootstrap) return;
    const trigger = document.querySelector(`[data-bs-target="${CSS.escape(link.dataset.showTab)}"]`);
    if (!trigger) return;
    e.preventDefault();
    bootstrap.Tab.getOrCreateInstance(trigger).show();
    trigger.scrollIntoView({ behavior: "smooth", block: "start" });
  });

  // ---------- Abrir la pestaña indicada en la URL (#reviews) ----------
  if (location.hash) {
    const trigger = document.querySelector(`[data-bs-target="${CSS.escape(location.hash)}"]`);
    if (trigger && window.bootstrap) bootstrap.Tab.getOrCreateInstance(trigger).show();
  }
})();
