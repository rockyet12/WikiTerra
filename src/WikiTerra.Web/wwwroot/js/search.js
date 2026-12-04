/* ============================================================
   WikiTerra — buscador global
   Atajo Ctrl/Cmd+K, foco del input, scroll de la opción activa
   y gestión del overlay (bloqueo de scroll, Esc global, trampa de Tab).
   ============================================================ */

const FOCUSABLE =
    'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

let dotNetRef = null;
let handler = null;
let overlay = null;

function isTypingTarget(target) {
    if (!target) return false;
    const tag = target.tagName;
    if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return true;
    return target.isContentEditable === true;
}

export function registerSearchShortcut(ref) {
    unregisterSearchShortcut();
    dotNetRef = ref;

    handler = (event) => {
        const key = event.key?.toLowerCase();

        if ((event.ctrlKey || event.metaKey) && key === "k") {
            event.preventDefault();
            dotNetRef?.invokeMethodAsync("ToggleFromShortcut");
            return;
        }

        if (key === "/" && !isTypingTarget(event.target)) {
            event.preventDefault();
            dotNetRef?.invokeMethodAsync("ToggleFromShortcut");
        }
    };

    window.addEventListener("keydown", handler, { passive: false });
}

export function unregisterSearchShortcut() {
    if (handler) {
        window.removeEventListener("keydown", handler);
        handler = null;
    }
    dotNetRef = null;
    closeOverlay(false);
}

export function focusSearchInput(id = "gs-input") {
    const input = document.getElementById(id);
    if (!input) return false;

    if (input.value) input.select();
    else input.focus();

    if (document.activeElement !== input) input.focus();
    return true;
}

export function scrollOptionIntoView(id) {
    const el = document.getElementById(id);
    if (!el) return;
    const box = el.closest(".gs__body");
    if (!box) {
        el.scrollIntoView({ block: "nearest" });
        return;
    }

    const elRect = el.getBoundingClientRect();
    const boxRect = box.getBoundingClientRect();

    if (elRect.top < boxRect.top) {
        box.scrollTop -= boxRect.top - elRect.top + 8;
    } else if (elRect.bottom > boxRect.bottom) {
        box.scrollTop += elRect.bottom - boxRect.bottom + 8;
    }
}

export function lockBodyScroll(lock) {
    document.body.style.overflow = lock ? "hidden" : "";
}

/* ---------------- Overlay ---------------- */
function trapTab(event) {
    const dialog = overlay?.dialog;
    if (!dialog) return;

    const items = Array.from(dialog.querySelectorAll(FOCUSABLE))
        .filter((el) => el.tabIndex !== -1 && el.getClientRects().length > 0);
    if (items.length === 0) return;

    const first = items[0];
    const last = items[items.length - 1];
    const active = document.activeElement;
    const outside = !dialog.contains(active);

    if (event.shiftKey && (active === first || outside)) {
        event.preventDefault();
        last.focus();
    } else if (!event.shiftKey && (active === last || outside)) {
        event.preventDefault();
        first.focus();
    }
}

function handleOverlayKeys(event) {
    if (!overlay) return;

    if (event.key === "Escape") {
        // El input del buscador ya gestiona Esc desde Blazor; se evita cerrar dos veces.
        if (isTypingTarget(event.target)) return;
        event.preventDefault();
        event.stopPropagation();
        dotNetRef?.invokeMethodAsync("CloseFromShortcut");
        return;
    }

    if (event.key === "Tab") trapTab(event);
}

export function openOverlay(dialogId) {
    closeOverlay(false);

    const dialog = document.getElementById(dialogId);
    if (!dialog) return false;

    overlay = {
        dialog,
        previous: document.activeElement instanceof HTMLElement ? document.activeElement : null
    };

    document.body.style.overflow = "hidden";
    document.addEventListener("keydown", handleOverlayKeys, true);
    return true;
}

export function closeOverlay(restoreFocus = true) {
    document.removeEventListener("keydown", handleOverlayKeys, true);

    const previous = overlay?.previous;
    overlay = null;

    document.body.style.overflow = "";
    if (restoreFocus && previous && document.contains(previous)) {
        previous.focus({ preventScroll: true });
    }
}
