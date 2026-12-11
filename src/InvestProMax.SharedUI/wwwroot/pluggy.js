(() => {
    let pluggyScriptPromise = null;

    function carregarPluggyConnectScript() {
        if (window.PluggyConnect) {
            return Promise.resolve();
        }
        if (pluggyScriptPromise) {
            return pluggyScriptPromise;
        }

        pluggyScriptPromise = new Promise((resolve, reject) => {
            const script = document.createElement("script");
            script.src = "https://cdn.pluggy.ai/pluggy-connect/v2.7.0/pluggy-connect.js";
            script.async = true;
            script.onload = () => {
                if (window.PluggyConnect) {
                    resolve();
                } else {
                    pluggyScriptPromise = null;
                    reject(new Error("PluggyConnect não ficou disponível após carregar o script."));
                }
            };
            script.onerror = () => {
                pluggyScriptPromise = null;
                reject(new Error("Não foi possível carregar o widget Pluggy Connect (verifique a conexão com a internet)."));
            };
            document.head.appendChild(script);
        });

        return pluggyScriptPromise;
    }

    window.investProMaxAbrirPluggyConnect = async (connectToken, selectedConnectorId, updateItemId, dotNetRef) => {
        await carregarPluggyConnectScript();

        const options = {
            connectToken: connectToken,
            onSuccess: (itemData) => {
                const itemId = itemData && itemData.item && itemData.item.id ? itemData.item.id : "";
                dotNetRef.invokeMethodAsync("OnPluggySuccessAsync", itemId);
            },
            onError: (err) => {
                const msg = (err && (err.message || err.data?.message)) || "Erro durante a conexão com a instituição financeira.";
                dotNetRef.invokeMethodAsync("OnPluggyErrorAsync", msg);
            },
            onClose: () => {
                dotNetRef.invokeMethodAsync("OnPluggyCloseAsync");
            }
        };

        if (selectedConnectorId && selectedConnectorId > 0) {
            options.selectedConnectorId = selectedConnectorId;
        }

        if (updateItemId) {
            options.updateItem = updateItemId;
        }

        const pluggyConnect = new window.PluggyConnect(options);
        pluggyConnect.init();
    };
})();
