window.resourceCard = {
    async saved(id) {
        const url = new URL(location.href);
        const registration = url.searchParams.get("_clayParentRefresh");
        url.searchParams.delete("parentId");
        url.searchParams.delete("copyID");
        url.searchParams.set("id", String(id));
        history.replaceState(history.state, "", url);
        if (!registration) return true;
        try {
            return !!(await window.opener?.clayFormWindow?.refreshOpenedChild(window, registration));
        } catch {
            return false;
        }
    }
};
