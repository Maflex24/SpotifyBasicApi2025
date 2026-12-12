window.libraryControls = (() => {
    const initialized = new WeakSet();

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

        const action = event.target.closest("button");
        for (const actions of document.querySelectorAll(".library-result-actions[open]")) {
            if (!actions.contains(event.target) || action) {
                if (action && actions.contains(action)) actions.querySelector("summary").focus();
                actions.open = false;
            }
        }
    });

    document.addEventListener("keydown", event => {
        if (event.key !== "Escape" || !(event.target instanceof Element)) return;

        const actions = event.target.closest(".library-result-actions[open]");
        if (!actions) return;

        actions.open = false;
        actions.querySelector("summary").focus();
    });

    return { openDrawer, closeDrawer };
})();
