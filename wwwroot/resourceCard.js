window.resourceCard = {
    returnLegacy(id, duplicate) {
        const query = new URL(location.href).searchParams;
        if (!window.opener || query.has("_clayParentRefresh") || !Number.isSafeInteger(id) || id < 1) return false;
        window.returnValue = duplicate ? String(id) + ",dublicate" : id;
        window.close();
        return true;
    },
    async saved(id) {
        const url = new URL(location.href);
        const registration = url.searchParams.get("_clayParentRefresh");
        for (const key of [...url.searchParams.keys()]) {
            if (["new", "text", "id", "parentid", "copyid"].includes(key.toLowerCase())) url.searchParams.delete(key);
        }
        url.searchParams.set("id", String(id));
        history.replaceState(history.state, "", url);
        return this.notifyTree(registration);
    },
    async notifyTree(registration = new URL(location.href).searchParams.get("_clayParentRefresh")) {
        if (!registration) return true;
        try {
            return !!(await window.opener?.clayFormWindow?.refreshOpenedChild(window, registration));
        } catch {
            return false;
        }
    }
};
