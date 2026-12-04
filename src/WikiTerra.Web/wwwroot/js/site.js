/* ============================================================
   WikiTerra — módulo de sitio
   Animaciones GSAP, scroll reveal, tilt, cookies, lightbox.
   ============================================================ */

const reducedMotion = () =>
    window.matchMedia("(prefers-reduced-motion: reduce)").matches;

const hasGsap = () => typeof window.gsap !== "undefined" && !reducedMotion();

/* ---------------- Cookies ---------------- */
export function getCookie(name) {
    const target = name + "=";
    for (const raw of document.cookie.split(";")) {
        const c = raw.trim();
        if (c.startsWith(target)) return decodeURIComponent(c.slice(target.length));
    }
    return null;
}

export function setCookie(name, value, days = 365) {
    const expires = new Date(Date.now() + days * 864e5).toUTCString();
    document.cookie = `${name}=${encodeURIComponent(value)}; expires=${expires}; path=/; SameSite=Lax`;
    return value;
}

/** Returns a stable per-browser token used by IProgressService. */
export function getOrCreateToken(name = "wikiterra_token") {
    const existing = getCookie(name);
    if (existing && existing.length >= 8) return existing;
    const value = makeToken();
    setCookie(name, value, 400);
    return value;
}

function makeToken() {
    const bytes = new Uint8Array(16);
    if (window.crypto?.getRandomValues) {
        window.crypto.getRandomValues(bytes);
    } else {
        for (let i = 0; i < bytes.length; i++) bytes[i] = Math.floor(Math.random() * 256);
    }
    return Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("");
}

/* ---------------- localStorage ---------------- */
export function getLocal(key, fallback = null) {
    try {
        const raw = window.localStorage.getItem(key);
        return raw === null ? fallback : raw;
    } catch {
        return fallback;
    }
}

export function setLocal(key, value) {
    try {
        window.localStorage.setItem(key, value);
    } catch {
        /* modo privado / cuota llena */
    }
    return value;
}

/* ---------------- Tema de dificultad compartido ---------------- */
export const DIFFICULTY_KEY = "wikiterra_difficulty";

export function readDifficulty() {
    return getLocal(DIFFICULTY_KEY, "Classic");
}

export function writeDifficulty(value) {
    return setLocal(DIFFICULTY_KEY, value);
}

/* ---------------- Scroll reveal ---------------- */
let revealObserver = null;
let revealMutation = null;

const REVEAL_SELECTOR = "[data-reveal]:not(.is-revealed)";

export function initReveal(root = document) {
    if (reducedMotion()) {
        document.querySelectorAll("[data-reveal]").forEach((el) => el.classList.add("is-revealed"));
        return;
    }

    if (!revealObserver) {
        revealObserver = new IntersectionObserver(
            (entries) => {
                for (const entry of entries) {
                    if (!entry.isIntersecting) continue;
                    const el = entry.target;
                    const delay = Number(el.dataset.revealDelay || 0);
                    setTimeout(() => el.classList.add("is-revealed"), delay);
                    revealObserver.unobserve(el);
                }
            },
            { rootMargin: "0px 0px -8% 0px", threshold: 0.08 }
        );
    }

    observeNewReveals(root);

    // Blazor renders data-bound content after the first paint, so new [data-reveal] nodes keep
    // appearing. A MutationObserver picks them up without every page having to re-announce them.
    if (!revealMutation) {
        revealMutation = new MutationObserver((mutations) => {
            for (const mutation of mutations) {
                for (const node of mutation.addedNodes) {
                    if (node.nodeType !== 1) continue;
                    if (node.matches?.(REVEAL_SELECTOR)) revealObserver.observe(node);
                    node.querySelectorAll?.(REVEAL_SELECTOR).forEach((el) => revealObserver.observe(el));
                }
            }
        });

        revealMutation.observe(document.body, { childList: true, subtree: true });
    }

    // Safety net: anything already in the viewport is revealed even if the observer missed it
    // (e.g. a hydration cycle that replaced the node reference).
    requestAnimationFrame(() => revealInViewport(root));
}

function observeNewReveals(root) {
    const scope = root?.querySelectorAll ? root : document;
    const elements = [];
    if (scope.matches?.(REVEAL_SELECTOR)) elements.push(scope);
    scope.querySelectorAll?.(REVEAL_SELECTOR).forEach((el) => elements.push(el));
    elements.forEach((el) => revealObserver.observe(el));
}

function revealInViewport(root = document) {
    const viewportHeight = window.innerHeight || document.documentElement.clientHeight;
    const scope = root?.querySelectorAll ? root : document;
    scope.querySelectorAll?.(REVEAL_SELECTOR).forEach((el) => {
        const rect = el.getBoundingClientRect();
        if (rect.top < viewportHeight * 0.95 && rect.bottom > 0) {
            const delay = Number(el.dataset.revealDelay || 0);
            setTimeout(() => el.classList.add("is-revealed"), delay);
            revealObserver?.unobserve(el);
        }
    });
}

export function refreshAnimations() {
    initReveal(document);
    initTilt(document);
    initLightboxTriggers();
    initAnchors();
    initHero();
    initHeroDust();
    initCounters(document);
    document.querySelectorAll("[data-anim-group]").forEach(animateGroup);
}

/* ---------------- Tilt 3D de cards ---------------- */
export function initTilt(root = document) {
    if (reducedMotion()) return;

    root.querySelectorAll("[data-tilt]").forEach((el) => {
        if (el.dataset.tiltReady === "1") return;
        el.dataset.tiltReady = "1";

        const strength = Number(el.dataset.tilt) || 6;

        const move = (event) => {
            const rect = el.getBoundingClientRect();
            const px = (event.clientX - rect.left) / rect.width;
            const py = (event.clientY - rect.top) / rect.height;
            const ry = (px - 0.5) * strength * 2;
            const rx = (0.5 - py) * strength * 2;
            el.style.transform = `perspective(900px) rotateX(${rx}deg) rotateY(${ry}deg) translateY(-4px)`;
            el.style.setProperty("--mx", `${px * 100}%`);
            el.style.setProperty("--my", `${py * 100}%`);
        };

        const leave = () => {
            el.style.transform = "";
            el.style.removeProperty("--mx");
            el.style.removeProperty("--my");
        };

        el.addEventListener("pointermove", move);
        el.addEventListener("pointerleave", leave);
        el.addEventListener("blur", leave);
    });
}

/* ---------------- Hero de inicio ---------------- */
export function initHero() {
    const hero = document.querySelector("[data-hero]");
    if (!hero) return;
    if (hero.dataset.heroReady === "1") return;
    hero.dataset.heroReady = "1";

    if (!hasGsap()) {
        hero.querySelectorAll("[data-hero-item]").forEach((el) => {
            el.style.opacity = "1";
            el.style.transform = "none";
        });
        return;
    }

    const gsap = window.gsap;
    const items = hero.querySelectorAll("[data-hero-item]");

    // Desactiva la animación CSS de respaldo una vez GSAP está listo para hacerse cargo.
    document.documentElement.classList.add("gsap-ready");

    gsap.fromTo(
        items,
        { opacity: 0, y: 26 },
        { opacity: 1, y: 0, duration: 0.9, stagger: 0.11, ease: "power3.out", delay: 0.1 }
    );

    const logo = hero.querySelector("[data-hero-logo]");
    if (logo) {
        gsap.fromTo(
            logo,
            { letterSpacing: "0.32em", scale: 0.94 },
            { letterSpacing: "0.02em", scale: 1, duration: 1.3, ease: "power2.out" }
        );
    }

    const layers = hero.querySelectorAll("[data-parallax]");
    if (layers.length && !reducedMotion()) {
        let raf = 0;
        hero.addEventListener("pointermove", (event) => {
            if (raf) return;
            raf = requestAnimationFrame(() => {
                raf = 0;
                const rect = hero.getBoundingClientRect();
                const dx = (event.clientX - rect.width / 2) / rect.width;
                const dy = (event.clientY - rect.height / 2) / rect.height;
                layers.forEach((layer) => {
                    const depth = Number(layer.dataset.parallax) || 1;
                    layer.style.transform = `translate3d(${dx * depth * 22}px, ${dy * depth * 16}px, 0)`;
                });
            });
        });

        hero.addEventListener("pointerleave", () => {
            layers.forEach((layer) => {
                layer.style.transform = "translate3d(0,0,0)";
            });
        });
    }

    const scrollHint = hero.querySelector("[data-hero-scroll]");
    if (scrollHint && !reducedMotion()) {
        gsap.to(scrollHint, {
            y: 8,
            repeat: -1,
            yoyo: true,
            duration: 1.4,
            ease: "sine.inOut"
        });
    }
}

/** Animates a group of items as a staggered batch (used on detail pages). */
function animateGroup(group) {
    const targets = group.querySelectorAll("[data-anim-item]");
    if (!targets.length) return;

    if (!hasGsap()) {
        targets.forEach((t) => {
            t.style.opacity = "1";
            t.style.transform = "none";
        });
        return;
    }

    window.gsap.fromTo(
        targets,
        { opacity: 0, y: 14 },
        { opacity: 1, y: 0, duration: 0.5, stagger: 0.05, ease: "power2.out" }
    );
}

/* ---------------- Contador animado de stats ---------------- */
export function initCounters(root = document) {
    const nodes = root.querySelectorAll("[data-count-to]");
    if (!nodes.length) return;

    nodes.forEach((node) => {
        const target = Number(node.dataset.countTo);
        if (!Number.isFinite(target)) return;

        // Blazor hidrata antes de que lleguen los datos: se re-anima cuando el valor cambia.
        if (node.dataset.countLast === String(target)) return;
        node.dataset.countLast = String(target);

        if (reducedMotion() || !window.gsap) {
            node.textContent = node.dataset.countDisplay || target.toLocaleString("es-ES");
            return;
        }

        const state = { value: 0 };
        window.gsap.to(state, {
            value: target,
            duration: 1.4,
            ease: "power2.out",
            delay: Number(node.dataset.countDelay || 0),
            onUpdate: () => {
                node.textContent = Math.round(state.value).toLocaleString("es-ES");
            }
        });
    });
}

/* ---------------- Foco programático ---------------- */
export function focusElement(id) {
    const el = document.getElementById(id);
    if (!el) return false;
    el.focus();
    return document.activeElement === el;
}

/* ---------------- Lightbox ---------------- */
let lightbox = null;
let lightboxReturn = null;

function ensureLightbox() {
    if (lightbox) return lightbox;

    lightbox = document.createElement("div");
    lightbox.className = "lb";
    lightbox.setAttribute("role", "dialog");
    lightbox.setAttribute("aria-modal", "true");
    lightbox.setAttribute("aria-label", "Vista ampliada de la imagen");
    lightbox.innerHTML = `
        <div class="lb__backdrop" data-lb-close></div>
        <figure class="lb__figure">
            <img class="lb__img" alt="" />
            <figcaption class="lb__caption"></figcaption>
            <button type="button" class="lb__close" data-lb-close aria-label="Cerrar imagen ampliada">×</button>
        </figure>`;
    document.body.appendChild(lightbox);

    lightbox.addEventListener("click", (event) => {
        if (event.target.closest("[data-lb-close]")) closeLightbox();
    });

    return lightbox;
}

function onLightboxKey(event) {
    if (event.key === "Escape") {
        event.preventDefault();
        closeLightbox();
        return;
    }

    if (event.key === "Tab") {
        event.preventDefault();
        lightbox?.querySelector(".lb__close")?.focus();
    }
}

/** Opens the shared lightbox with the given source and caption. */
export function openLightbox(src, caption = "", alt = "") {
    if (!src) return;
    const lb = ensureLightbox();
    const img = lb.querySelector(".lb__img");
    img.src = src;
    img.alt = alt || caption || "Imagen ampliada";
    lb.querySelector(".lb__caption").textContent = caption;
    lb.classList.add("lb--open");
    document.body.style.overflow = "hidden";
    document.addEventListener("keydown", onLightboxKey);

    lightboxReturn = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    lb.querySelector(".lb__close").focus();
}

export function closeLightbox() {
    if (!lightbox) return;
    lightbox.classList.remove("lb--open");
    document.body.style.overflow = "";
    document.removeEventListener("keydown", onLightboxKey);

    if (lightboxReturn && document.contains(lightboxReturn)) lightboxReturn.focus({ preventScroll: true });
    lightboxReturn = null;
}

/* Delegación en document: los nodos que re-renderiza Blazor (pestañas de botín, paginación,
   filtros) no necesitan volver a engancharse uno a uno. */
function delegatedLightbox(event) {
    const trigger = event.target?.closest?.("[data-lightbox]");
    if (!trigger) return;

    if (event.type === "keydown" && event.key !== "Enter" && event.key !== " ") return;

    event.preventDefault();
    openLightbox(trigger.dataset.lightbox, trigger.dataset.lightboxCaption || "", trigger.dataset.lightboxAlt || "");
}

let lightboxDelegated = false;

function initLightboxTriggers() {
    if (lightboxDelegated) return;
    lightboxDelegated = true;

    document.addEventListener("click", delegatedLightbox);
    document.addEventListener("keydown", delegatedLightbox);
}

/* ---------------- Smooth scroll a anclas ---------------- */
function delegatedAnchor(event) {
    const link = event.target?.closest?.('a[href^="#"]:not([href="#"])');
    if (!link) return;

    const id = link.getAttribute("href").slice(1);
    const target = document.getElementById(id);
    if (!target) return;

    event.preventDefault();
    target.scrollIntoView({ behavior: reducedMotion() ? "auto" : "smooth", block: "start" });
    if (!target.hasAttribute("tabindex")) target.setAttribute("tabindex", "-1");
    target.focus({ preventScroll: true });
    history.replaceState(null, "", "#" + id);
}

let anchorsDelegated = false;

function initAnchors() {
    if (anchorsDelegated) return;
    anchorsDelegated = true;
    document.addEventListener("click", delegatedAnchor);
}

/* ---------------- Splash de partículas del hero ---------------- */
function initHeroDust() {
    const canvas = document.querySelector("[data-hero-dust]");
    if (!canvas || reducedMotion()) return;
    if (canvas.dataset.dustReady === "1") return;
    canvas.dataset.dustReady = "1";

    const ctx = canvas.getContext("2d");
    if (!ctx) return;

    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    let width = 0;
    let height = 0;
    let particles = [];
    let frame = 0;

    const resize = () => {
        const rect = canvas.getBoundingClientRect();
        width = rect.width;
        height = rect.height;
        canvas.width = Math.round(width * dpr);
        canvas.height = Math.round(height * dpr);
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

        const count = Math.min(56, Math.max(18, Math.round((width * height) / 26000)));
        particles = Array.from({ length: count }, () => ({
            x: Math.random() * width,
            y: Math.random() * height,
            r: 0.7 + Math.random() * 2.1,
            vy: -0.12 - Math.random() * 0.45,
            vx: (Math.random() - 0.5) * 0.22,
            alpha: 0.15 + Math.random() * 0.5,
            hue: Math.random() > 0.55 ? "232,176,75" : "87,201,139"
        }));
    };

    const draw = () => {
        ctx.clearRect(0, 0, width, height);
        for (const p of particles) {
            ctx.beginPath();
            ctx.fillStyle = `rgba(${p.hue},${p.alpha})`;
            ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
            ctx.fill();

            p.y += p.vy;
            p.x += p.vx;

            if (p.y < -4) {
                p.y = height + 4;
                p.x = Math.random() * width;
            }
            if (p.x < -4) p.x = width + 4;
            if (p.x > width + 4) p.x = -4;
        }
        frame = window.requestAnimationFrame(draw);
    };

    resize();
    draw();

    const ro = new ResizeObserver(() => resize());
    ro.observe(canvas);

    document.addEventListener("visibilitychange", () => {
        if (document.hidden) {
            window.cancelAnimationFrame(frame);
        } else {
            frame = window.requestAnimationFrame(draw);
        }
    });
}

/* ---------------- Bootstrap del sitio ---------------- */
export function initSite() {
    document.documentElement.classList.remove("no-js");
    initReveal(document);
    initTilt(document);
    initLightboxTriggers();
    initAnchors();
    initHero();
    initHeroDust();
    initCounters(document);
    document.querySelectorAll("[data-anim-group]").forEach(animateGroup);
}

/** Scroll restoration helper for client-side navigation. */
export function scrollToTop() {
    window.scrollTo({ top: 0, behavior: reducedMotion() ? "auto" : "smooth" });
}

if (typeof window !== "undefined") {
    window.wikiterra = { getOrCreateToken, getCookie, setCookie, readDifficulty, writeDifficulty };
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initSite, { once: true });
    } else {
        initSite();
    }
}
