window.sidebarTooltips = (() => {
    const menus = new WeakMap();
    let nextTooltipId = 0;

    function isCollapsed(root) {
        return root.classList.contains("is-collapsed")
            && window.matchMedia("(min-width: 641px)").matches;
    }

    function observe(root) {
        disconnect(root);

        const tooltip = document.createElement("div");
        tooltip.id = `sidebar-menu-tooltip-${++nextTooltipId}`;
        tooltip.className = "sidebar-nav-tooltip";
        tooltip.setAttribute("role", "tooltip");
        tooltip.hidden = true;
        document.body.appendChild(tooltip);

        const controller = new AbortController();
        const options = { signal: controller.signal };
        let activeTarget = null;
        let focusFrame = null;

        function cancelFocus() {
            if (focusFrame !== null) window.cancelAnimationFrame(focusFrame);
            focusFrame = null;
        }

        function hide() {
            if (activeTarget) {
                const descriptions = (activeTarget.getAttribute("aria-describedby") ?? "")
                    .split(" ").filter(id => id && id !== tooltip.id);
                if (descriptions.length > 0)
                    activeTarget.setAttribute("aria-describedby", descriptions.join(" "));
                else
                    activeTarget.removeAttribute("aria-describedby");
                activeTarget = null;
            }
            tooltip.hidden = true;
        }

        function getTarget(element) {
            const target = element instanceof Element ? element.closest("[data-sidebar-label]") : null;
            return target && root.contains(target) ? target : null;
        }

        function show(target) {
            if (!target || !isCollapsed(root)) return;
            hide();
            activeTarget = target;
            tooltip.textContent = target.dataset.sidebarLabel;
            tooltip.hidden = false;

            const bounds = target.getBoundingClientRect();
            const maxLeft = Math.max(8, window.innerWidth - tooltip.offsetWidth - 8);
            const maxTop = Math.max(8, window.innerHeight - tooltip.offsetHeight - 8);
            tooltip.style.left = `${Math.min(bounds.right + 8, maxLeft)}px`;
            tooltip.style.top = `${Math.max(8, Math.min(bounds.top + (bounds.height - tooltip.offsetHeight) / 2, maxTop))}px`;

            const descriptions = target.getAttribute("aria-describedby");
            target.setAttribute("aria-describedby", descriptions ? `${descriptions} ${tooltip.id}` : tooltip.id);
        }

        root.addEventListener("pointerover", event => {
            const target = getTarget(event.target);
            if (target && !target.contains(event.relatedTarget)) show(target);
        }, options);
        root.addEventListener("pointerout", event => {
            const target = getTarget(event.target);
            if (target && target === activeTarget && !target.contains(event.relatedTarget)) hide();
        }, options);
        root.addEventListener("focusin", event => {
            const target = getTarget(event.target);
            cancelFocus();
            focusFrame = window.requestAnimationFrame(() => {
                focusFrame = null;
                if (document.activeElement === target) show(target);
            });
        }, options);
        root.addEventListener("focusout", () => { cancelFocus(); hide(); }, options);
        root.addEventListener("click", () => { cancelFocus(); hide(); }, options);
        window.addEventListener("keydown", event => {
            if (event.key === "Escape") { cancelFocus(); hide(); }
        }, options);
        window.addEventListener("scroll", hide, { capture: true, signal: controller.signal });
        window.addEventListener("resize", () => { cancelFocus(); hide(); }, options);

        const observer = new MutationObserver(hide);
        observer.observe(root, { attributes: true, attributeFilter: ["class"] });
        menus.set(root, { controller, observer, tooltip, hide, cancelFocus });
    }

    function disconnect(root) {
        const menu = menus.get(root);
        if (!menu) return;
        menu.controller.abort();
        menu.observer.disconnect();
        menu.cancelFocus();
        menu.hide();
        menu.tooltip.remove();
        menus.delete(root);
    }

    function focusFolder(root, folderId) {
        const summary = root.querySelector(`[data-folder-id="${folderId}"] > summary`);
        summary?.focus();
        summary?.scrollIntoView({ block: "nearest" });
    }

    return { observe, disconnect, isCollapsed, focusFolder };
})();
