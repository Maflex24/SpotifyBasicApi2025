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

    function closeDisclosure(element) {
        const disclosure = element?.closest(openDisclosures);
        if (!disclosure) return;

        disclosure.open = false;
        disclosure.querySelector("summary").focus();
    }

    document.addEventListener("click", event => {
        if (!(event.target instanceof Element)) return;

        const action = event.target.closest("a, button");
        for (const disclosure of document.querySelectorAll(openDisclosures)) {
            if (!disclosure.contains(event.target)) {
                disclosure.open = false;
            } else if (action && !action.hasAttribute("data-keep-disclosure-open")) {
                closeDisclosure(disclosure);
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
        closeDisclosure(event.target);
    });

    window.addEventListener("scroll", () => {
        const accountMenu = document.querySelector(".session-menu[open]");
        if (accountMenu) accountMenu.open = false;
    }, { passive: true });

    return { openDrawer, closeDrawer, closeDisclosure };
})();
