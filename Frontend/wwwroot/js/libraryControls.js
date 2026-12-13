window.libraryControls = (() => {
    const initialized = new WeakSet();
    const openDisclosures = "details[data-dismissable-disclosure][open]";

    function openDrawer(dialog) {
        if (!dialog?.isConnected || dialog.open) return;

        if (!initialized.has(dialog)) {
            let pressedOnBackdrop = false;
            dialog.addEventListener("pointerdown", event => {
                pressedOnBackdrop = event.target === dialog;
            });
            dialog.addEventListener("click", event => {
                if (pressedOnBackdrop && event.target === dialog) closeDrawer(dialog);
                pressedOnBackdrop = false;
            });
            initialized.add(dialog);
        }

        dialog.showModal();
    }

    function closeDrawer(dialog) {
        if (dialog?.open) dialog.close();
    }

    document.addEventListener("click", event => {
        if (!(event.target instanceof Element)) return;

        const action = event.target.closest("a, button");
        for (const disclosure of document.querySelectorAll(openDisclosures)) {
            if (!disclosure.contains(event.target) || action) {
                if (action && disclosure.contains(action)) disclosure.querySelector("summary").focus();
                disclosure.open = false;
            }
        }
    });

    document.addEventListener("focusin", event => {
        for (const disclosure of document.querySelectorAll(openDisclosures)) {
            if (!disclosure.contains(event.target)) disclosure.open = false;
        }
    });

    document.addEventListener("keydown", event => {
        if (event.key !== "Escape" || !(event.target instanceof Element)) return;
        const disclosure = event.target.closest(openDisclosures);
        if (!disclosure) return;

        disclosure.open = false;
        disclosure.querySelector("summary").focus();
    });

    window.addEventListener("scroll", () => {
        const accountMenu = document.querySelector(".session-menu[open]");
        if (accountMenu) accountMenu.open = false;
    }, { passive: true });

    return { openDrawer, closeDrawer };
})();
