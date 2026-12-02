const state = {
    view: "inicio", types: [], shelters: [], supplies: [], supporters: [], stock: [], profiles: [], users: [],
    shelterId: "", shelterEdit: null, supplyEdit: null, profileEdit: null, userEdit: null, adminTab: "usuarios",
    online: true, syncNote: "", municipality: null, wizard: false, step: 1, draft: null,
    session: null, permissions: null,
    fieldTab: "familias", fieldShelterId: "", kits: [], families: [], team: null,
    occurrences: [], referrals: [], deliveries: [], lessons: [], report: null, transition: null, searchHits: null, memberDraft: [],
    mapInstance: null, inspectionId: null, inspection: null
};
const organs = ["Defesa Civil", "Assistência Social", "Saúde", "Educação", "Parceiro"];
const queueKey = "redeabrigo-fila";
const tokenKey = "redeabrigo-token";
const deviceId = localStorage.getItem("redeabrigo-device") || `tablet-${crypto.randomUUID()}`;
localStorage.setItem("redeabrigo-device", deviceId);

const view = document.querySelector("#view");
const net = document.querySelector("#net");
const toast = document.querySelector("#toast");
const orgSelect = document.querySelector("#org");
const loginScreen = document.querySelector("#login-screen");
const appShell = document.querySelector("#app-shell");
orgSelect.value = localStorage.getItem("redeabrigo-orgao") || organs[0];
orgSelect.addEventListener("change", () => localStorage.setItem("redeabrigo-orgao", orgSelect.value));
const device = document.querySelector("#device");
device.textContent = "Aparelho";
device.title = deviceId;

document.querySelectorAll(".tabs button").forEach(button => {
    button.addEventListener("click", () => open(button.dataset.view));
});
document.querySelector("#logout-btn").addEventListener("click", () => logout());
document.querySelector("#login-form").addEventListener("submit", event => login(event));

function say(text) {
    toast.hidden = false;
    toast.textContent = text;
    clearTimeout(say.timer);
    say.timer = setTimeout(() => { toast.hidden = true; }, 3200);
}

function token() { return localStorage.getItem(tokenKey) || ""; }

async function api(path, options = {}) {
    const headers = { "Content-Type": "application/json", ...(options.headers || {}) };
    if (token()) headers.Authorization = "Bearer " + token();
    const response = await fetch("/api" + path, { ...options, headers });
    const text = await response.text();
    let body = {};
    try { body = text ? JSON.parse(text) : {}; } catch { body = text; }
    if (response.status === 401 && path !== "/auth/login") {
        clearSession();
        showLogin("Sessão encerrada. Entre de novo.");
        throw new Error("Sessão encerrada.");
    }
    if (!response.ok) throw new Error(typeof body === "string" && body ? body : "Não foi possível salvar.");
    return body;
}

function clearSession() {
    localStorage.removeItem(tokenKey);
    state.session = null;
    state.permissions = null;
}

function showLogin(message) {
    appShell.hidden = true;
    loginScreen.hidden = false;
    const alert = document.querySelector("#login-alert");
    if (message) {
        alert.hidden = false;
        alert.textContent = message;
    } else {
        alert.hidden = true;
    }
}

function showApp() {
    loginScreen.hidden = true;
    appShell.hidden = false;
    document.querySelector("#user-pill").textContent = state.session?.user?.name || "Usuário";
    if (state.session?.user?.organ) {
        orgSelect.value = state.session.user.organ;
        localStorage.setItem("redeabrigo-orgao", orgSelect.value);
    }
    applyMenuPermissions();
}

function can(flag) {
    return !!(state.permissions && state.permissions[flag]);
}

function applyMenuPermissions() {
    const map = {
        inicio: can("canManageMunicipality") || can("canManageShelters") || can("canManageSupporters") || can("canManageSupplies") || can("canManageStock") || can("canUseField") || can("canManageUsers"),
        abrigos: can("canManageShelters"),
        mapa: can("canManageShelters") || can("canUseField") || can("canManageMunicipality"),
        apoiadores: can("canManageSupporters"),
        mantimentos: can("canManageSupplies"),
        estoque: can("canManageStock"),
        campo: can("canUseField"),
        admin: can("canManageUsers")
    };
    document.querySelectorAll(".tabs button[data-perm]").forEach(button => {
        button.hidden = !map[button.dataset.perm];
    });
    document.querySelectorAll(".nav-label").forEach(label => {
        const next = label.nextElementSibling;
        let visible = false;
        let node = next;
        while (node && !node.classList?.contains("nav-label")) {
            if (node.matches?.("button[data-perm]") && !node.hidden) visible = true;
            node = node.nextElementSibling;
        }
        label.hidden = !visible;
    });
    if (!map[state.view]) {
        state.view = Object.keys(map).find(key => map[key]) || "inicio";
    }
}

async function login(event) {
    event.preventDefault();
    const form = new FormData(event.target);
    const alert = document.querySelector("#login-alert");
    try {
        const result = await api("/auth/login", {
            method: "POST",
            body: JSON.stringify({ login: form.get("login"), password: form.get("password") })
        });
        localStorage.setItem(tokenKey, result.token);
        state.session = result;
        state.permissions = result.permissions;
        showApp();
        say("Bem-vindo, " + result.user.name + ".");
        open(state.view);
    } catch {
        alert.hidden = false;
        alert.textContent = "Usuário ou senha inválidos.";
    }
}

async function logout() {
    try { await api("/auth/logout", { method: "POST" }); } catch { /* ignore */ }
    clearSession();
    showLogin();
}

async function bootstrap() {
    if (!token()) {
        showLogin();
        return;
    }
    try {
        const me = await api("/auth/me");
        state.session = me;
        state.permissions = me.permissions;
        showApp();
        open(state.view);
    } catch {
        clearSession();
        showLogin();
    }
}

function offline(error) {
    return !state.online || error instanceof TypeError;
}

function queue() { return JSON.parse(localStorage.getItem(queueKey) || "[]"); }
function saveQueue(items) { localStorage.setItem(queueKey, JSON.stringify(items)); }

async function syncQueue() {
    const items = queue();
    if (!items.length || !state.online) return { applied: [], duplicated: [] };
    const result = await api("/sync", {
        method: "POST",
        body: JSON.stringify({ deviceId: `${orgSelect.value}:${deviceId}`, operations: items })
    });
    const done = new Set([...(result.applied || []), ...(result.duplicated || [])]);
    saveQueue(items.filter(item => !done.has(item.idempotencyKey)));
    state.syncNote = (result.duplicated || []).length
        ? `${result.duplicated.length} operação(ões) já estavam na base e não foram gravadas de novo.`
        : "";
    return result;
}

async function loadBase() {
    try {
        [state.types, state.shelters, state.supplies, state.supporters, state.municipality] = await Promise.all([
            api("/tipos-abrigo"), api("/abrigos"), api("/mantimentos"), api("/apoiadores"), api("/municipio")
        ]);
        state.online = true;
        await syncQueue();
        if (queue().length === 0) {
            [state.shelters, state.supplies, state.supporters, state.municipality] = await Promise.all([
                api("/abrigos"), api("/mantimentos"), api("/apoiadores"), api("/municipio")
            ]);
        }
    } catch {
        state.online = false;
    }
    net.textContent = state.online ? "base conectada" : "sem base — fila local";
    net.className = "pill " + (state.online ? "on" : "off");
    document.querySelectorAll(".tabs button").forEach(button => button.classList.toggle("on", button.dataset.view === state.view));
}

function open(name) {
    state.view = name;
    render();
}

function field(name, label, value = "", type = "text") {
    const decimal = /latitude|longitude|area|m2|squareMeters|liters/i.test(name);
    const extra = type === "number" ? (decimal ? ` step="any" inputmode="decimal"` : ` step="1" min="0"`) : "";
    return `<label>${label}<input name="${name}" type="${type}" value="${escape(value)}"${extra}></label>`;
}

// Mensagens de validação do navegador em português (evita "Please enter a valid value...").
document.addEventListener("invalid", event => {
    const input = event.target;
    if (!(input instanceof HTMLInputElement || input instanceof HTMLSelectElement || input instanceof HTMLTextAreaElement)) return;
    const v = input.validity;
    let message = "";
    if (v.valueMissing) message = "Preencha este campo.";
    else if (v.typeMismatch) message = "Informe um valor válido.";
    else if (v.badInput) message = "Digite um número válido (use ponto ou vírgula para decimais).";
    else if (v.stepMismatch) message = "Informe um valor válido.";
    else if (v.rangeUnderflow) message = `O valor deve ser maior ou igual a ${input.min}.`;
    else if (v.rangeOverflow) message = `O valor deve ser menor ou igual a ${input.max}.`;
    else if (v.patternMismatch) message = input.title || "Formato inválido.";
    input.setCustomValidity(message);
}, true);
document.addEventListener("input", event => {
    if (event.target instanceof HTMLInputElement) event.target.setCustomValidity("");
}, true);

function escape(value) {
    return String(value ?? "").replace(/[&<>"']/g, char => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[char]));
}

function typeOptions(selected) {
    return state.types.map(type => `<option value="${type.id}" ${type.id === selected ? "selected" : ""}>${escape(type.name)} · ${type.installation === "Movel" ? "móvel" : "fixa"}</option>`).join("");
}

function supporterChecks(selected = []) {
    if (!state.supporters.length) return "<p>Cadastre um apoiador antes de vinculá-lo.</p>";
    return `<div class="list">${state.supporters.map(item => `<label><span><input type="checkbox" name="supporters" value="${item.id}" ${selected.includes(item.id) ? "checked" : ""}> ${escape(item.name)} · ${escape(item.kind)}</span></label>`).join("")}</div>`;
}

async function render() {
    if (!state.session) return;
    await loadBase();
    applyMenuPermissions();
    if (state.view === "inicio") return renderHome();
    if (state.view === "abrigos") return renderShelters();
    if (state.view === "mapa") return renderMap();
    if (state.view === "mantimentos") return renderSupplies();
    if (state.view === "estoque") return renderStock();
    if (state.view === "apoiadores") return renderSupporters();
    if (state.view === "admin") return renderAdmin();
    return renderField();
}

async function renderHome() {
    const waiting = queue().length;
    let panel = {
        abrigos: state.shelters.length,
        preCadastros: state.shelters.filter(s => s.phase === "PreCadastro").length,
        planejados: state.shelters.filter(s => s.phase === "Planejado").length,
        ativos: state.shelters.filter(s => s.phase === "Ativo").length,
        desativados: state.shelters.filter(s => s.phase === "Desativado").length,
        ocupacao: state.shelters.reduce((sum, shelter) => sum + shelter.currentOccupancy, 0),
        capacidade: state.shelters.reduce((sum, shelter) => sum + shelter.maxCapacity, 0),
        mantimentos: state.supplies.length,
        apoiadores: state.supporters.length
    };
    if (state.online) panel = { ...panel, ...await api("/painel").catch(() => ({})) };
    const city = state.municipality || { name: "Pinhais", state: "PR", squareMetersPerPerson: 3.5, planningDays: 7, peoplePerSink: 10, peoplePerToilet: 20, peoplePerShower: 25, waterLitersPerPersonPerDay: 15 };
    document.querySelector("#subtitle").textContent = `${city.name} - ${city.state} · ${orgSelect.value}`;
    view.innerHTML = `
        <section class="panel">
            <h2>Implantação municipal</h2>
            <p>${escape(city.name)} - ${escape(city.state)} usa ${city.squareMetersPerPerson} m² por pessoa, ciclo de ${city.planningDays} dias, 1 lavatório para ${city.peoplePerSink}, 1 sanitário para ${city.peoplePerToilet} e 1 chuveiro para ${city.peoplePerShower}.</p>
            ${can("canManageMunicipality") ? `<form id="city-form" class="grid">
                <div class="row">${field("name", "Município", city.name)}${field("state", "UF", city.state)}</div>
                <div class="row">${field("squareMetersPerPerson", "m² por pessoa", city.squareMetersPerPerson, "number")}${field("planningDays", "Dias do ciclo", city.planningDays, "number")}${field("waterLitersPerPersonPerDay", "Litros de água por pessoa/dia", city.waterLitersPerPersonPerDay, "number")}</div>
                <div class="row">${field("peoplePerSink", "Pessoas por lavatório", city.peoplePerSink, "number")}${field("peoplePerToilet", "Pessoas por sanitário", city.peoplePerToilet, "number")}${field("peoplePerShower", "Pessoas por chuveiro", city.peoplePerShower, "number")}</div>
                <button class="primary" type="submit">Salvar parâmetros</button>
            </form>` : "<p>Somente leitura dos parâmetros municipais neste perfil.</p>"}
        </section>
        <section class="grid cards" style="margin-top:12px">
            <article class="card"><span>Abrigos</span><strong>${panel.abrigos}</strong><em>${panel.preCadastros} pré-cadastro · ${panel.planejados} planejado · ${panel.ativos} ativo · ${panel.desativados} desativado</em></article>
            <article class="card"><span>Ocupação</span><strong>${panel.ocupacao}</strong><em>de ${panel.capacidade} vagas no município</em></article>
            <article class="card"><span>Serviços ativos</span><strong>${panel.percentualServicosAtivos ?? 0}%</strong><em>média nos abrigos em operação</em></article>
            <article class="card"><span>Moradia</span><strong>${panel.familiasAguardandoMoradia ?? 0}</strong><em>famílias ainda aguardando solução${panel.tempoMedioAtivacaoHoras != null ? ` · ativação média ${panel.tempoMedioAtivacaoHoras} h` : ""}</em></article>
        </section>
        <section class="panel" style="margin-top:12px">
            <h2>Abrigos do município</h2>
            <div class="list">${state.shelters.map(shelter => `<article class="item"><strong>${escape(shelter.name)}</strong> <span class="tag">${phaseName(shelter.phase)}</span><p>${escape(shelter.city || "Município não informado")} · ${shelter.areaM2} m² · ocupação ${shelter.currentOccupancy}/${shelter.maxCapacity} · referência ${shelter.estimatedCapacity}</p></article>`).join("") || "<p>Nenhum abrigo cadastrado.</p>"}</div>
        </section>
        <section class="panel" style="margin-top:12px">
            <h2>Tipos de instalação</h2>
            <div class="list">${state.types.map(type => `<article class="item"><strong>${escape(type.name)}</strong> <span class="tag">${type.installation === "Movel" ? "móvel" : "fixa"}</span><p>${escape(type.description)}</p></article>`).join("")}</div>
            <form id="type-form" class="grid" style="margin-top:12px">
                <div class="row">${field("name", "Novo tipo")}<label>Instalação<select name="installation"><option>Fixa</option><option>Movel</option></select></label></div>
                ${field("description", "Descrição")}
                <button class="primary" type="submit">Cadastrar tipo</button>
            </form>
        </section>`;
    document.querySelector("#city-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        const payload = {
            name: data.name, state: data.state,
            squareMetersPerPerson: Number(data.squareMetersPerPerson), planningDays: Number(data.planningDays),
            waterLitersPerPersonPerDay: Number(data.waterLitersPerPersonPerDay),
            peoplePerSink: Number(data.peoplePerSink), peoplePerToilet: Number(data.peoplePerToilet), peoplePerShower: Number(data.peoplePerShower)
        };
        try {
            state.municipality = await api("/municipio", { method: "PUT", body: JSON.stringify(payload) });
            say("Parâmetros do município salvos na base.");
        } catch (error) {
            if (offline(error)) {
                const items = queue();
                items.push({ idempotencyKey: crypto.randomUUID(), entity: "Municipality", entityId: state.municipality?.id || crypto.randomUUID(), municipality: payload });
                saveQueue(items);
                state.municipality = { ...state.municipality, ...payload };
                say("Sem base. Os parâmetros ficaram na fila do aparelho.");
            } else { say(error.message); return; }
        }
        open("inicio");
    });
    document.querySelector("#type-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        await api("/tipos-abrigo", { method: "POST", body: JSON.stringify(data) });
        say("Tipo de abrigo cadastrado.");
        open("inicio");
    });
}

async function renderShelters() {
    const city = state.municipality || { name: "Pinhais", state: "PR" };
    if (state.inspectionId) return renderInspection();
    document.querySelector("#subtitle").textContent = `Criar abrigo em ${city.name} - ${city.state}`;
    view.innerHTML = state.wizard ? wizardMarkup() : `
        <div class="actions"><button class="primary" id="new-shelter" type="button">Novo abrigo, passo a passo</button></div>
        <div class="list">${state.shelters.map(shelterCard).join("") || "<p>Nenhum abrigo cadastrado.</p>"}</div>`;
    document.querySelector("#new-shelter")?.addEventListener("click", () => beginShelter(null));
    document.querySelectorAll(".edit-shelter").forEach(button => button.addEventListener("click", () => beginShelter(state.shelters.find(item => item.id === button.dataset.id))));
    document.querySelectorAll(".inspect-shelter").forEach(button => button.addEventListener("click", () => beginInspection(button.dataset.id)));
    bindWizard();
}

function shelterCard(shelter) {
    const rooms = shelter.layout ? shelter.layout.roomReception + shelter.layout.roomDormitory + shelter.layout.roomDining + shelter.layout.roomHealth + shelter.layout.roomStorage + shelter.layout.roomRecreation : 0;
    return `<article class="item">
        <strong>${escape(shelter.name)}</strong>
        <span class="tag">${escape(shelter.typeName || "sem tipo")}</span>
        <span class="tag">${phaseName(shelter.phase)}</span>
        <span class="tag ${aptitudeClass(shelter.aptitude)}">${aptitudeName(shelter.aptitude)}</span>
        <p class="${shelter.isRiskArea ? "banner-risk" : "banner-safe"}">${shelter.isRiskArea ? "Área de risco" : "Fora de área de risco"}</p>
        <p>${escape(shelter.city || "Município não informado")} · ${shelter.address || "endereço não informado"} · ${shelter.district || "bairro não informado"}</p>
        <p>${shelter.areaM2} m² · ${shelter.currentOccupancy}/${shelter.maxCapacity} pessoas · referência ${shelter.estimatedCapacity}${rooms ? ` · ${rooms} salas/setores` : ""}</p>
        ${shelter.aptitudeSummary ? `<p>${escape(shelter.aptitudeSummary)}</p>` : ""}
        ${shelter.capacityJustification ? `<p>Justificativa: ${escape(shelter.capacityJustification)}</p>` : ""}
        <div class="actions">
            <button class="ghost edit-shelter" type="button" data-id="${shelter.id}">Editar</button>
            <button class="primary inspect-shelter" type="button" data-id="${shelter.id}">Roteiro de vistoria</button>
        </div>
    </article>`;
}

function aptitudeName(value) {
    return { Apto: "Apto", ComPendencias: "Com pendências", NaoApto: "Não apto", Pendente: "Vistoria pendente" }[value] || "Vistoria pendente";
}

function aptitudeClass(value) {
    return { Apto: "ok-tag", ComPendencias: "warn-tag", NaoApto: "bad-tag", Pendente: "" }[value] || "";
}

async function beginInspection(shelterId) {
    state.wizard = false;
    state.inspectionId = shelterId;
    try {
        state.inspection = await api(`/abrigos/${shelterId}/vistoria`);
    } catch (error) {
        say(error.message);
        state.inspectionId = null;
        return;
    }
    open("abrigos");
}

async function renderInspection() {
    const shelter = state.shelters.find(s => s.id === state.inspectionId);
    const data = state.inspection;
    if (!data) {
        state.inspectionId = null;
        return renderShelters();
    }
    document.querySelector("#subtitle").textContent = `Vistoria · ${shelter?.name || "Abrigo"}`;
    const metrics = data.metrics || {};
    const actors = data.actors?.length ? data.actors : [{ organ: "Defesa Civil", name: "", role: "Coordenação" }];
    const checklist = data.checklist || [];
    const areas = [...new Set(checklist.map(i => i.area))];
    const evaluation = data.evaluation || {};
    view.innerHTML = `
        <section class="panel grid">
            <h1>Roteiro de vistoria e aptidão</h1>
            <p>Checklist estruturado por espaços. Funciona offline: se a base cair, a vistoria fica na fila do aparelho.</p>
            <div class="estimate">
                <strong>${aptitudeName(evaluation.aptitude || data.aptitude)}</strong>
                <p>${escape(evaluation.summary || data.summary || "Preencha o roteiro e salve para calcular a aptidão.")}</p>
                ${evaluation.estimatedCapacity != null ? `<p>Capacidade estimada: ${evaluation.estimatedCapacity} · colchonetes: ${evaluation.mattressesNeeded ?? "—"} · sanitários necessários: ${evaluation.toiletsNeeded ?? "—"} (gap ${evaluation.toiletsGap ?? 0}) · fogões ref. 250 pessoas: ${evaluation.stoveSetsNeeded ?? "—"}</p>` : ""}
                ${(evaluation.issues || []).length ? `<p class="warn">${evaluation.issues.map(escape).join(" · ")}</p>` : ""}
            </div>
            <form id="inspection-form" class="grid">
                <h2>1. Contexto e atores</h2>
                <p class="${shelter?.isRiskArea ? "banner-risk" : "banner-safe"}">${shelter?.isRiskArea ? "Local em área de risco — bloqueia aptidão." : "Fora de área de risco."}</p>
                <label>Vínculo com plano de contingência<input name="contingencyPlanRef" value="${escape(data.contingencyPlanRef || "")}" placeholder="Ex.: Plano municipal 2026 / COE"></label>
                <div id="actors-box" class="list">${actors.map((a, i) => actorRow(a, i)).join("")}</div>
                <div class="actions"><button type="button" class="ghost" id="add-actor">+ Ator / responsável</button></div>

                <h2>2. Recepção e triagem</h2>
                <div class="row">${field("receptionAreaM2", "Metragem da recepção (m²)", metrics.receptionAreaM2 || "", "number")}</div>
                <label class="check"><input type="checkbox" name="hasTriageSocialWorker" ${metrics.hasTriageSocialWorker ? "checked" : ""}> Assistente social na triagem</label>
                <label class="check"><input type="checkbox" name="hasTriageHealth" ${metrics.hasTriageHealth ? "checked" : ""}> Profissional de saúde/enfermagem</label>
                <label class="check"><input type="checkbox" name="hasTriageCivilDefense" ${metrics.hasTriageCivilDefense ? "checked" : ""}> Agente de Defesa Civil</label>

                <h2>3. Instalações sanitárias</h2>
                <div class="row">
                    ${field("bathroomsTotal", "Banheiros totais", metrics.bathroomsTotal || "", "number")}
                    ${field("bathroomsFemale", "Femininos", metrics.bathroomsFemale || "", "number")}
                    ${field("bathroomsMale", "Masculinos", metrics.bathroomsMale || "", "number")}
                    ${field("bathroomsAccessible", "Acessíveis", metrics.bathroomsAccessible || "", "number")}
                </div>

                <h2>4. Cozinha e refeitório</h2>
                <label class="check"><input type="checkbox" name="kitchenExists" ${metrics.kitchenExists ? "checked" : ""}> Há cozinha/refeitório</label>
                <div class="row">
                    ${field("diningAreaM2", "Área do refeitório (m²)", metrics.diningAreaM2 || "", "number")}
                    ${field("stoveBurners", "Bocas de fogão", metrics.stoveBurners || "", "number")}
                    ${field("kitchenSinks", "Torneiras/pias", metrics.kitchenSinks || "", "number")}
                    <label>Tipo de gás
                        <select name="gasType">
                            ${[["NaoInformado","Não informado"],["Encanado","Encanado/rua"],["Botijao","Botijão"]].map(([v,l]) => `<option value="${v}" ${metrics.gasType === v ? "selected" : ""}>${l}</option>`).join("")}
                        </select>
                    </label>
                </div>
                <label class="check"><input type="checkbox" name="gasOutsideKitchen" ${metrics.gasOutsideKitchen ? "checked" : ""}> Botijão/gás fora da cozinha</label>

                <h2>5. Salas / alojamentos</h2>
                <div class="row">
                    ${field("roomsCount", "Qtd. de salas", metrics.roomsCount || "", "number")}
                    ${field("roomsAreaM2", "Metragem das salas (m²)", metrics.roomsAreaM2 || "", "number")}
                </div>
                <label class="check"><input type="checkbox" name="roomsCanAdaptDormitory" ${metrics.roomsCanAdaptDormitory ? "checked" : ""}> Possível adaptar para alojamento</label>

                <h2>6. Área externa, infraestrutura e segurança</h2>
                <label class="check"><input type="checkbox" name="vehicleAccessLight" ${metrics.vehicleAccessLight ? "checked" : ""}> Acesso veículos leves</label>
                <label class="check"><input type="checkbox" name="vehicleAccessHeavy" ${metrics.vehicleAccessHeavy ? "checked" : ""}> Acesso veículos pesados</label>
                <label class="check"><input type="checkbox" name="hasFence" ${metrics.hasFence ? "checked" : ""}> Cercamento/fechamento</label>
                <label class="check"><input type="checkbox" name="hasSpda" ${metrics.hasSpda ? "checked" : ""}> SPDA</label>
                ${field("waterTankLiters", "Reservatório/cisterna (L)", metrics.waterTankLiters || "", "number")}

                <h2>7. Checklist Conforme / Não conforme / Pendente</h2>
                ${areas.map(area => `
                    <section class="panel" style="box-shadow:none">
                        <h2>${escape(area)}</h2>
                        <div class="list">${checklist.filter(i => i.area === area).map(checkItemRow).join("")}</div>
                    </section>`).join("")}

                <div class="actions">
                    <button class="ghost" id="cancel-inspection" type="button">Voltar</button>
                    <button class="primary" type="submit">Salvar vistoria e calcular aptidão</button>
                </div>
            </form>
        </section>`;
    document.querySelector("#cancel-inspection")?.addEventListener("click", () => {
        state.inspectionId = null;
        state.inspection = null;
        open("abrigos");
    });
    document.querySelector("#add-actor")?.addEventListener("click", () => {
        document.querySelector("#actors-box")?.insertAdjacentHTML("beforeend", actorRow({ organ: "Assistência Social", name: "", role: "" }, document.querySelectorAll(".actor-row").length));
    });
    document.querySelector("#inspection-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const form = event.target;
        const payload = collectInspection(form);
        try {
            state.inspection = await api(`/abrigos/${state.inspectionId}/vistoria`, { method: "PUT", body: JSON.stringify(payload) });
            say(state.inspection.evaluation?.summary || state.inspection.summary || "Vistoria salva.");
            open("abrigos");
        } catch (error) {
            if (offline(error)) {
                enqueue({
                    idempotencyKey: crypto.randomUUID(),
                    entity: "ShelterInspection",
                    entityId: state.inspectionId,
                    inspection: { shelterId: state.inspectionId, ...payload }
                });
                say("Sem base. A vistoria ficou na fila do aparelho.");
                state.inspectionId = null;
                open("abrigos");
            } else say(error.message);
        }
    });
}

function actorRow(actor, index) {
    return `<article class="item actor-row" data-i="${index}">
        <div class="row">
            <label>Órgão<input name="organ" value="${escape(actor.organ || "")}" list="organs-list"></label>
            <label>Nome<input name="actorName" value="${escape(actor.name || "")}"></label>
            <label>Função<input name="actorRole" value="${escape(actor.role || "")}"></label>
        </div>
        <datalist id="organs-list"><option>Defesa Civil</option><option>Assistência Social</option><option>Saúde</option><option>Educação</option><option>Obras</option><option>Parceiro</option></datalist>
    </article>`;
}

function checkItemRow(item) {
    return `<article class="item check-row" data-code="${escape(item.code)}">
        <strong>${escape(item.label)}</strong>${item.critical ? ' <span class="tag warn-tag">crítico</span>' : ""}
        <label>Situação
            <select name="status">
                <option value="Pendente" ${item.status === "Pendente" ? "selected" : ""}>Pendente</option>
                <option value="Conforme" ${item.status === "Conforme" ? "selected" : ""}>Conforme</option>
                <option value="NaoConforme" ${item.status === "NaoConforme" ? "selected" : ""}>Não conforme</option>
            </select>
        </label>
        <label>Observação<input name="notes" value="${escape(item.notes || "")}"></label>
    </article>`;
}

function collectInspection(form) {
    const num = name => Number(form.elements[name]?.value || 0);
    const check = name => !!form.elements[name]?.checked;
    return {
        contingencyPlanRef: form.elements.contingencyPlanRef.value,
        receptionAreaM2: num("receptionAreaM2"),
        hasTriageSocialWorker: check("hasTriageSocialWorker"),
        hasTriageHealth: check("hasTriageHealth"),
        hasTriageCivilDefense: check("hasTriageCivilDefense"),
        bathroomsTotal: num("bathroomsTotal"),
        bathroomsFemale: num("bathroomsFemale"),
        bathroomsMale: num("bathroomsMale"),
        bathroomsAccessible: num("bathroomsAccessible"),
        kitchenExists: check("kitchenExists"),
        diningAreaM2: num("diningAreaM2"),
        gasType: form.elements.gasType.value,
        gasOutsideKitchen: check("gasOutsideKitchen"),
        kitchenSinks: num("kitchenSinks"),
        stoveBurners: num("stoveBurners"),
        roomsCount: num("roomsCount"),
        roomsAreaM2: num("roomsAreaM2"),
        roomsCanAdaptDormitory: check("roomsCanAdaptDormitory"),
        vehicleAccessLight: check("vehicleAccessLight"),
        vehicleAccessHeavy: check("vehicleAccessHeavy"),
        hasFence: check("hasFence"),
        hasSpda: check("hasSpda"),
        waterTankLiters: num("waterTankLiters"),
        actors: [...form.querySelectorAll(".actor-row")].map(row => ({
            organ: row.querySelector("[name=organ]").value,
            name: row.querySelector("[name=actorName]").value,
            role: row.querySelector("[name=actorRole]").value
        })).filter(a => a.organ || a.name),
        checklist: [...form.querySelectorAll(".check-row")].map(row => ({
            code: row.dataset.code,
            status: row.querySelector("[name=status]").value,
            notes: row.querySelector("[name=notes]").value
        }))
    };
}

function beginShelter(shelter) {
    state.shelterEdit = shelter?.id || null;
    state.step = 1;
    state.draft = shelter ? draftFromShelter(shelter) : blankDraft();
    state.wizard = true;
    open("abrigos");
}

function blankDraft() {
    const city = state.municipality || { name: "Pinhais" };
    return {
        name: "", city: city.name || "", address: "", district: "", responsibleName: "", phone: "",
        shelterTypeId: state.types[0]?.id || "", phase: "PreCadastro", isRiskArea: false, isPreApproved: false,
        latitude: "", longitude: "", floorPlanPath: "",
        areaM2: "", toilets: 0, showers: 0, sinks: 0, roomReception: 0, roomDormitory: 0, roomDining: 0,
        roomHealth: 0, roomStorage: 0, roomRecreation: 0, infants: 0, accessibleBeds: 0, petSpaces: 0,
        isAccessible: false, hasVentilation: false, hasPotableWater: false, hasPower: false,
        keepsFamiliesTogether: false, hasReducedMobility: false, hasHealthIsolation: false, hasSecurityLighting: false,
        hasFoodService: false, hasHealthService: false, hasPsychosocialSupport: false, hasCommunityBoard: false,
        eventStartedAt: "", plannedDeactivationAt: "", activationTargetHours: 48,
        contingencyNote: "", coeContact: "", intermunicipalNote: "",
        manualCapacity: "", capacityJustification: "", notes: "", supporterIds: []
    };
}

function draftFromShelter(shelter) {
    const layout = shelter.layout || {};
    const profile = shelter.profile || {};
    return {
        ...blankDraft(),
        name: shelter.name, city: shelter.city, address: shelter.address, district: shelter.district,
        responsibleName: shelter.responsibleName, phone: shelter.phone, shelterTypeId: shelter.shelterTypeId,
        phase: shelter.phase, isRiskArea: shelter.isRiskArea, isPreApproved: !!profile.isPreApproved,
        latitude: shelter.latitude ?? "", longitude: shelter.longitude ?? "", floorPlanPath: shelter.floorPlanPath || "",
        areaM2: shelter.areaM2, toilets: shelter.toilets, showers: layout.showers || 0, sinks: layout.sinks || 0,
        roomReception: layout.roomReception || 0, roomDormitory: layout.roomDormitory || 0, roomDining: layout.roomDining || 0,
        roomHealth: layout.roomHealth || 0, roomStorage: layout.roomStorage || 0, roomRecreation: layout.roomRecreation || 0,
        infants: layout.infants || 0, accessibleBeds: profile.accessibleBeds || 0, petSpaces: profile.petSpaces || 0,
        isAccessible: !!layout.isAccessible, hasVentilation: !!layout.hasVentilation, hasPotableWater: !!layout.hasPotableWater,
        hasPower: !!layout.hasPower, keepsFamiliesTogether: !!layout.keepsFamiliesTogether,
        hasReducedMobility: !!layout.hasReducedMobility, hasHealthIsolation: !!layout.hasHealthIsolation,
        hasSecurityLighting: !!layout.hasSecurityLighting,
        hasFoodService: !!profile.hasFoodService, hasHealthService: !!profile.hasHealthService,
        hasPsychosocialSupport: !!profile.hasPsychosocialSupport, hasCommunityBoard: !!profile.hasCommunityBoard,
        eventStartedAt: toLocalInput(profile.eventStartedAt), plannedDeactivationAt: toLocalInput(profile.plannedDeactivationAt),
        activationTargetHours: profile.activationTargetHours || 48,
        contingencyNote: profile.contingencyNote || "", coeContact: profile.coeContact || "",
        intermunicipalNote: profile.intermunicipalNote || "",
        manualCapacity: shelter.capacityJustification ? shelter.maxCapacity : "",
        capacityJustification: shelter.capacityJustification || "", notes: shelter.notes || "",
        supporterIds: shelter.supporterIds || []
    };
}

function toLocalInput(value) {
    if (!value) return "";
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return "";
    const pad = n => String(n).padStart(2, "0");
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

function fromLocalInput(value) {
    if (!value) return null;
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

function wizardMarkup() {
    const draft = state.draft;
    const titles = ["Local e risco", "Metragem e salas", "Governança e ciclo", "Cartilha e capacidade", "Dimensionamento"];
    const steps = titles.map((title, index) => `<span class="${index + 1 === state.step ? "on" : ""} ${index + 1 < state.step ? "done" : ""}">${index + 1}. ${title}</span>`).join("");
    return `<form id="shelter-form" class="panel grid">
        <h1>${state.shelterEdit ? "Editar abrigo" : "Criar abrigo"}</h1>
        <div class="steps">${steps}</div>
        <p id="shelter-alert" class="alert" hidden></p>
        ${stepFields(draft)}
        <div class="actions">
            ${state.step > 1 ? `<button class="ghost" id="wizard-back" type="button">Voltar</button>` : ""}
            <button class="ghost" id="wizard-cancel" type="button">Cancelar</button>
            <button class="primary" type="submit">${state.step === 5 ? "Salvar abrigo" : "Continuar"}</button>
        </div>
    </form>`;
}

function stepFields(draft) {
    if (state.step === 1) return `
        ${riskBanner(draft.isRiskArea)}
        <div class="row">${field("name", "Nome", draft.name)}${field("city", "Município", draft.city)}</div>
        <div class="row">${field("address", "Endereço", draft.address)}${field("district", "Bairro", draft.district)}</div>
        <div class="row">${field("responsibleName", "Responsável", draft.responsibleName)}${field("phone", "Telefone", draft.phone, "tel")}</div>
        <div class="row"><label>Tipo de instalação<select name="shelterTypeId" required>${typeOptions(draft.shelterTypeId)}</select></label><label>Situação<select name="phase">${phaseOptions(draft.phase)}</select></label></div>
        <div class="row">${field("latitude", "Latitude", draft.latitude, "number")}${field("longitude", "Longitude", draft.longitude, "number")}</div>
        <div class="actions"><button type="button" class="ghost" id="geocode-btn">Localizar endereço no mapa</button></div>
        ${state.shelterEdit ? `<label>Croqui / planta<input type="file" id="croqui-file" accept="image/*,.pdf"><span class="hint">${draft.floorPlanPath ? `Atual: ${escape(draft.floorPlanPath)}` : "Opcional — PNG, JPG ou PDF"}</span></label>` : "<p class=\"hint\">Depois de salvar o abrigo, edite para anexar o croqui.</p>"}
        <label class="check"><input type="checkbox" name="isRiskArea" ${draft.isRiskArea ? "checked" : ""}> Local em área de risco</label>`;
    if (state.step === 2) {
        const rule = standards();
        return `
        <p class="estimate">Referência de ${escape((state.municipality || {}).name || "Pinhais")}: ${rule.squareMetersPerPerson} m²/pessoa · 1 lavatório/${rule.peoplePerSink} · 1 sanitário/${rule.peoplePerToilet} · 1 chuveiro/${rule.peoplePerShower} · ciclo ${rule.planningDays} dias.</p>
        <div class="row">${field("areaM2", "Área útil em m²", draft.areaM2, "number")}${field("toilets", "Sanitários", draft.toilets, "number")}${field("sinks", "Lavatórios", draft.sinks, "number")}${field("showers", "Chuveiros", draft.showers, "number")}</div>
        <h2>Salas e setores</h2>
        <div class="row">${field("roomReception", "Recepção / triagem", draft.roomReception, "number")}${field("roomDormitory", "Alojamento", draft.roomDormitory, "number")}${field("roomDining", "Refeitório", draft.roomDining, "number")}</div>
        <div class="row">${field("roomHealth", "Saúde / isolamento", draft.roomHealth, "number")}${field("roomStorage", "Estoque / administração", draft.roomStorage, "number")}${field("roomRecreation", "Recreação", draft.roomRecreation, "number")}</div>
        <label class="check"><input type="checkbox" name="isAccessible" ${draft.isAccessible ? "checked" : ""}> Acessibilidade para pessoa com deficiência</label>
        <label class="check"><input type="checkbox" name="hasVentilation" ${draft.hasVentilation ? "checked" : ""}> Ventilação e conforto térmico</label>
        <label class="check"><input type="checkbox" name="hasPotableWater" ${draft.hasPotableWater ? "checked" : ""}> Água potável no local</label>
        <label class="check"><input type="checkbox" name="hasPower" ${draft.hasPower ? "checked" : ""}> Energia elétrica no local</label>`;
    }
    if (state.step === 3) return `
        <h2>Pré-aprovação, COE e contingência</h2>
        <label class="check"><input type="checkbox" name="isPreApproved" ${draft.isPreApproved ? "checked" : ""}> Local pré-aprovado no inventário municipal</label>
        <div class="row">
            <label>Início do evento / desastre<input name="eventStartedAt" type="datetime-local" value="${escape(draft.eventStartedAt)}"></label>
            <label>Previsão de desativação<input name="plannedDeactivationAt" type="datetime-local" value="${escape(draft.plannedDeactivationAt)}"></label>
            ${field("activationTargetHours", "Meta de ativação (horas)", draft.activationTargetHours, "number")}
        </div>
        <p class="hint">Meta de referência do artigo: ativar locais pré-estabelecidos em até 48 h (antes ~72 h).</p>
        ${field("coeContact", "Contato / referência do COE", draft.coeContact)}
        <label>Plano de contingência / inventário pré-alocado<textarea name="contingencyNote">${escape(draft.contingencyNote)}</textarea></label>
        <label>Atuação intermunicipal<textarea name="intermunicipalNote">${escape(draft.intermunicipalNote)}</textarea></label>
        <h2>Serviços e participação</h2>
        <label class="check"><input type="checkbox" name="hasFoodService" ${draft.hasFoodService ? "checked" : ""}> Alimentação prevista</label>
        <label class="check"><input type="checkbox" name="hasHealthService" ${draft.hasHealthService ? "checked" : ""}> Saúde no local</label>
        <label class="check"><input type="checkbox" name="hasPsychosocialSupport" ${draft.hasPsychosocialSupport ? "checked" : ""}> Apoio psicossocial</label>
        <label class="check"><input type="checkbox" name="hasCommunityBoard" ${draft.hasCommunityBoard ? "checked" : ""}> Comitê / participação da população afetada</label>
        <div class="row">${field("accessibleBeds", "Leitos acessíveis", draft.accessibleBeds, "number")}${field("petSpaces", "Vagas para pets", draft.petSpaces, "number")}</div>`;
    if (state.step === 4) {
        const plan = localDimension(draft).plan;
        return `
        <label class="check"><input type="checkbox" name="keepsFamiliesTogether" ${draft.keepsFamiliesTogether ? "checked" : ""}> Há espaço para a família permanecer junta</label>
        <label class="check"><input type="checkbox" name="hasReducedMobility" ${draft.hasReducedMobility ? "checked" : ""}> Há área para mobilidade reduzida</label>
        <label class="check"><input type="checkbox" name="hasHealthIsolation" ${draft.hasHealthIsolation ? "checked" : ""}> Há isolamento de saúde</label>
        <label class="check"><input type="checkbox" name="hasSecurityLighting" ${draft.hasSecurityLighting ? "checked" : ""}> Há segurança e iluminação</label>
        ${field("infants", "Crianças de colo", draft.infants, "number")}
        <h2>Apoiadores vinculados</h2>
        ${supporterChecks(draft.supporterIds)}
        <p class="estimate">${draft.areaM2 || 0} m² cabem ${plan.estimatedCapacity} pessoas, a ${standards().squareMetersPerPerson} m² por pessoa.</p>
        ${field("manualCapacity", "Capacidade manual", draft.manualCapacity, "number")}
        <label>Justificativa da capacidade<input name="capacityJustification" value="${escape(draft.capacityJustification)}" placeholder="Obrigatória quando a vaga difere da metragem"></label>
        <label>Notas<textarea name="notes">${escape(draft.notes)}</textarea></label>`;
    }
    const dimension = localDimension(draft);
    if (draft.serverLines?.length) dimension.lines = draft.serverLines;
    const groups = ["Capacidade", "Sanitário", "Móvel", "Maquinário", "Insumo"];
    return `${riskBanner(draft.isRiskArea)}
        <p class="estimate">Capacidade definida: <strong>${dimension.plan.appliedCapacity}</strong> pessoas. Referência da metragem: ${dimension.plan.estimatedCapacity}. Vagas: ${dimension.plan.vacancies}. Ciclo: ${standards().planningDays} dias.</p>
        ${dimension.plan.capacityWasAdjusted ? `<p>Justificativa: ${escape(draft.capacityJustification)}</p>` : ""}
        <p>Salas: recepção ${draft.roomReception}, alojamento ${draft.roomDormitory}, refeitório ${draft.roomDining}, saúde ${draft.roomHealth}, estoque ${draft.roomStorage}, recreação ${draft.roomRecreation}.</p>
        <p>Evento: ${draft.eventStartedAt ? new Date(draft.eventStartedAt).toLocaleString("pt-BR") : "não informado"} · meta ativação ${draft.activationTargetHours || 48} h · desativação prevista: ${draft.plannedDeactivationAt ? new Date(draft.plannedDeactivationAt).toLocaleString("pt-BR") : "não informada"}.</p>
        ${groups.map(group => `<section><h2>${group}</h2><div class="list">${dimension.lines.filter(line => line.group === group).map(line => `<article class="item"><strong>${escape(line.item)}</strong><p>Necessário ${line.needed} · no local/estoque ${line.onHand}${line.shortfall > 0 ? ` · <span class="warn">faltam ${line.shortfall}</span>` : " · <span class=\"ok\">atendido</span>"}</p></article>`).join("")}</div></section>`).join("")}
        <p id="dimension-note">${draft.serverLines ? "A falta de insumos usa o estoque já lançado neste abrigo." : "Sem consulta à base, a falta de insumos considera estoque zero."}</p>`;
}

function bindWizard() {
    const form = document.querySelector("#shelter-form");
    if (!form) return;
    form.addEventListener("submit", async event => {
        event.preventDefault();
        captureDraft(form);
        const alert = form.querySelector("#shelter-alert");
        const problem = wizardProblem();
        if (problem) { alert.hidden = false; alert.textContent = problem; return; }
        if (state.step < 5) {
            state.step += 1;
            if (state.step === 5) await fillStockGaps();
            open("abrigos");
            return;
        }
        await saveShelter();
    });
    form.querySelector("#wizard-back")?.addEventListener("click", () => { captureDraft(form); state.step -= 1; open("abrigos"); });
    form.querySelector("#wizard-cancel")?.addEventListener("click", () => { state.wizard = false; state.shelterEdit = null; open("abrigos"); });
    form.querySelector("[name=isRiskArea]")?.addEventListener("change", () => { captureDraft(form); open("abrigos"); });
    form.querySelector("[name=areaM2]")?.addEventListener("input", () => { captureDraft(form); const plan = localDimension(state.draft).plan; const box = form.querySelector(".estimate"); if (box) box.textContent = `${state.draft.areaM2 || 0} m² cabem ${plan.estimatedCapacity} pessoas, a ${standards().squareMetersPerPerson} m² por pessoa.`; });
    form.querySelector("#geocode-btn")?.addEventListener("click", async () => {
        captureDraft(form);
        try {
            const point = await geocodeAddress(state.draft.address, state.draft.city || "Pinhais", "PR");
            if (!point) { say("Endereço não encontrado no OpenStreetMap."); return; }
            state.draft.latitude = point.lat;
            state.draft.longitude = point.lng;
            form.elements.latitude.value = point.lat;
            form.elements.longitude.value = point.lng;
            say("Coordenadas preenchidas pelo Nominatim (mesmo do MelhorAí).");
        } catch { say("Não foi possível localizar o endereço agora."); }
    });
    form.querySelector("#croqui-file")?.addEventListener("change", async event => {
        const file = event.target.files?.[0];
        if (!file || !state.shelterEdit) return;
        const body = new FormData();
        body.append("file", file);
        try {
            const headers = {};
            if (token()) headers.Authorization = "Bearer " + token();
            const response = await fetch("/api/abrigos/" + state.shelterEdit + "/croqui", { method: "POST", headers, body });
            const text = await response.text();
            let payload = {};
            try { payload = text ? JSON.parse(text) : {}; } catch { payload = text; }
            if (!response.ok) throw new Error(typeof payload === "string" && payload ? payload : "Falha no upload.");
            state.draft.floorPlanPath = payload.floorPlanPath;
            say("Croqui anexado.");
            open("abrigos");
        } catch (error) { say(error.message); }
    });
}

function captureDraft(form) {
    const draft = state.draft;
    const take = (name, read) => { const el = form.elements[name]; if (el) draft[name] = read(el); };
    ["name", "city", "address", "district", "responsibleName", "phone", "shelterTypeId", "phase", "capacityJustification", "notes", "manualCapacity", "areaM2", "latitude", "longitude", "eventStartedAt", "plannedDeactivationAt", "contingencyNote", "coeContact", "intermunicipalNote"].forEach(name => take(name, el => el.value));
    ["toilets", "showers", "sinks", "infants", "roomReception", "roomDormitory", "roomDining", "roomHealth", "roomStorage", "roomRecreation", "activationTargetHours", "accessibleBeds", "petSpaces"].forEach(name => take(name, el => Number(el.value || 0)));
    ["isRiskArea", "isPreApproved", "isAccessible", "hasVentilation", "hasPotableWater", "hasPower", "keepsFamiliesTogether", "hasReducedMobility", "hasHealthIsolation", "hasSecurityLighting", "hasFoodService", "hasHealthService", "hasPsychosocialSupport", "hasCommunityBoard"].forEach(name => take(name, el => el.checked));
    if (form.elements.supporters) draft.supporterIds = [...form.querySelectorAll("[name=supporters]:checked")].map(el => el.value);
    if (draft.isPreApproved && draft.phase === "PreCadastro") draft.phase = "Planejado";
}

function wizardProblem() {
    const draft = state.draft;
    if (state.step === 1 && !String(draft.name || "").trim()) return "Informe o nome do abrigo.";
    if (state.step === 1 && !draft.shelterTypeId) return "Escolha o tipo de abrigo.";
    if (state.step >= 2 && Number(draft.areaM2) < 0) return "A área não pode ser negativa.";
    if (state.step >= 3 && Number(draft.activationTargetHours || 0) <= 0) return "Informe a meta de ativação em horas (ex.: 48).";
    if (state.step >= 4) {
        const plan = localDimension(draft).plan;
        if (draft.manualCapacity !== "" && Number(draft.manualCapacity) !== plan.estimatedCapacity && !String(draft.capacityJustification || "").trim())
            return "Capacidade diferente da metragem exige justificativa.";
    }
    return "";
}

function standards() {
    const city = state.municipality || {};
    return { squareMetersPerPerson: Number(city.squareMetersPerPerson || 3.5), planningDays: Number(city.planningDays || 7), peoplePerSink: Number(city.peoplePerSink || 10), peoplePerToilet: Number(city.peoplePerToilet || 20), peoplePerShower: Number(city.peoplePerShower || 25), waterLitersPerPersonPerDay: Number(city.waterLitersPerPersonPerDay || 15) };
}

function localDimension(draft) {
    const rule = standards();
    const area = Number(draft.areaM2 || 0);
    const estimated = area <= 0 ? 0 : Math.floor(area / rule.squareMetersPerPerson);
    const manual = draft.manualCapacity === "" || draft.manualCapacity == null ? null : Number(draft.manualCapacity);
    const applied = manual == null ? estimated : manual;
    const line = (group, item, needed, onHand = 0) => ({ group, item, needed, onHand, shortfall: Math.max(0, needed - onHand) });
    const people = applied;
    return {
        plan: { estimatedCapacity: estimated, appliedCapacity: applied, capacityWasAdjusted: manual !== null && manual !== estimated, vacancies: Math.max(0, applied) },
        lines: [
            line("Capacidade", "Pessoas", people),
            line("Sanitário", "Sanitários", people === 0 ? 0 : Math.ceil(people / rule.peoplePerToilet), Number(draft.toilets || 0)),
            line("Sanitário", "Lavatórios", people === 0 ? 0 : Math.ceil(people / rule.peoplePerSink), Number(draft.sinks || 0)),
            line("Sanitário", "Chuveiros", people === 0 ? 0 : Math.ceil(people / rule.peoplePerShower), Number(draft.showers || 0)),
            line("Móvel", "Colchonetes", people), line("Móvel", "Cobertores", people), line("Móvel", "Berços", Number(draft.infants || 0)),
            line("Móvel", "Mesas de refeitório", people === 0 ? 0 : Math.ceil(people / 8)), line("Móvel", "Cadeiras", people),
            line("Móvel", "Biombos de privacidade", people === 0 ? 0 : Math.ceil(people / 4)),
            line("Maquinário", "Gerador ou nobreak", draft.hasPower ? 0 : 1, draft.hasPower ? 1 : 0),
            line("Maquinário", "Reservatório ou bomba de água", draft.hasPotableWater ? 0 : 1, draft.hasPotableWater ? 1 : 0),
            line("Maquinário", "Iluminação de segurança", draft.hasSecurityLighting ? 0 : 1, draft.hasSecurityLighting ? 1 : 0),
            line("Insumo", "Água potável (L)", people * rule.waterLitersPerPersonPerDay * rule.planningDays),
            line("Insumo", "Cestas de alimento", people), line("Insumo", "Kits de higiene", people)
        ]
    };
}

async function fillStockGaps() {
    if (!state.online) return;
    try {
        const remote = await api("/abrigos/dimensionar", { method: "POST", body: JSON.stringify({
            areaM2: Number(state.draft.areaM2 || 0),
            manualCapacity: state.draft.manualCapacity === "" ? null : Number(state.draft.manualCapacity),
            capacityJustification: state.draft.capacityJustification,
            toilets: Number(state.draft.toilets || 0), showers: Number(state.draft.showers || 0), sinks: Number(state.draft.sinks || 0),
            infants: Number(state.draft.infants || 0), hasPower: !!state.draft.hasPower, hasPotableWater: !!state.draft.hasPotableWater,
            hasSecurityLighting: !!state.draft.hasSecurityLighting, shelterId: state.shelterEdit
        }) });
        state.draft.serverLines = remote.lines;
    } catch { state.draft.serverLines = null; }
}

function shelterPayload() {
    const draft = state.draft;
    return {
        name: draft.name, shelterTypeId: draft.shelterTypeId, phase: draft.isPreApproved && draft.phase === "PreCadastro" ? "Planejado" : draft.phase,
        address: draft.address, city: draft.city, district: draft.district,
        responsibleName: draft.responsibleName, phone: draft.phone, areaM2: Number(draft.areaM2 || 0), toilets: Number(draft.toilets || 0),
        isRiskArea: !!draft.isRiskArea, notes: draft.notes, isPreApproved: !!draft.isPreApproved,
        latitude: draft.latitude === "" || draft.latitude == null ? null : Number(draft.latitude),
        longitude: draft.longitude === "" || draft.longitude == null ? null : Number(draft.longitude),
        manualCapacity: draft.manualCapacity === "" ? null : Number(draft.manualCapacity),
        capacityJustification: draft.capacityJustification, supporterIds: draft.supporterIds || [],
        hasFoodService: !!draft.hasFoodService, hasHealthService: !!draft.hasHealthService,
        hasPsychosocialSupport: !!draft.hasPsychosocialSupport, hasCommunityBoard: !!draft.hasCommunityBoard,
        contingencyNote: draft.contingencyNote, coeContact: draft.coeContact, intermunicipalNote: draft.intermunicipalNote,
        eventStartedAt: fromLocalInput(draft.eventStartedAt), plannedDeactivationAt: fromLocalInput(draft.plannedDeactivationAt),
        activationTargetHours: Number(draft.activationTargetHours || 48),
        accessibleBeds: Number(draft.accessibleBeds || 0), petSpaces: Number(draft.petSpaces || 0),
        layout: {
            roomReception: Number(draft.roomReception || 0), roomDormitory: Number(draft.roomDormitory || 0), roomDining: Number(draft.roomDining || 0),
            roomHealth: Number(draft.roomHealth || 0), roomStorage: Number(draft.roomStorage || 0), roomRecreation: Number(draft.roomRecreation || 0),
            showers: Number(draft.showers || 0), sinks: Number(draft.sinks || 0), infants: Number(draft.infants || 0),
            isAccessible: !!draft.isAccessible, hasVentilation: !!draft.hasVentilation, hasPotableWater: !!draft.hasPotableWater, hasPower: !!draft.hasPower,
            keepsFamiliesTogether: !!draft.keepsFamiliesTogether, hasReducedMobility: !!draft.hasReducedMobility, hasHealthIsolation: !!draft.hasHealthIsolation, hasSecurityLighting: !!draft.hasSecurityLighting
        }
    };
}

async function saveShelter() {
    const payload = shelterPayload();
    try {
        if (state.shelterEdit) await api("/abrigos/" + state.shelterEdit, { method: "PUT", body: JSON.stringify(payload) });
        else await api("/abrigos", { method: "POST", body: JSON.stringify(payload) });
        say(state.shelterEdit ? "Abrigo atualizado na base." : "Abrigo salvo na base.");
        state.wizard = false;
        state.shelterEdit = null;
    } catch (error) {
        if (!offline(error)) { say(error.message); return; }
        const items = queue();
        items.push({ idempotencyKey: crypto.randomUUID(), entity: "Shelter", entityId: state.shelterEdit || crypto.randomUUID(), shelter: payload });
        saveQueue(items);
        state.wizard = false;
        state.shelterEdit = null;
        say("Sem base. O abrigo ficou na fila do aparelho.");
    }
    open("abrigos");
}

function riskBanner(isRisk) {
    return `<p class="${isRisk ? "banner-risk" : "banner-safe"}">${isRisk ? "Área de risco: o local exige alerta antes da ativação." : "Fora de área de risco."}</p>`;
}

async function geocodeAddress(address, city, state) {
    const query = [address, city, state, "Brasil"].filter(Boolean).join(", ");
    const response = await fetch(`https://nominatim.openstreetmap.org/search?q=${encodeURIComponent(query)}&format=json&limit=1`, {
        headers: { Accept: "application/json" }
    });
    if (!response.ok) return null;
    const rows = await response.json();
    if (!rows?.length) return null;
    return { lat: Number(rows[0].lat), lng: Number(rows[0].lon) };
}

async function renderMap() {
    document.querySelector("#subtitle").textContent = "Mapa municipal · Leaflet";
    view.innerHTML = `
        <section class="panel map-panel">
            <h1>Mapa dos abrigos</h1>
            <p>Clique no pin para ver croqui ou planta esquemática do abrigo.</p>
            <div class="map-legend">
                <span><i class="dot active"></i> Ativo</span>
                <span><i class="dot planned"></i> Planejado</span>
                <span><i class="dot draft"></i> Pré-cadastro</span>
                <span><i class="dot off"></i> Desativado</span>
                <span><i class="swatch risk"></i> Área de risco</span>
            </div>
            <div id="city-map" class="city-map" aria-label="Mapa da cidade"></div>
            <p id="map-note" class="hint">Carregando mapa…</p>
        </section>`;
    if (typeof L === "undefined") {
        document.querySelector("#map-note").textContent = "Leaflet não carregou. Confira a conexão.";
        return;
    }
    let payload;
    try {
        payload = await api("/mapa");
    } catch (error) {
        document.querySelector("#map-note").textContent = error.message;
        return;
    }
    const center = [payload.center?.lat || -25.4445, payload.center?.lng || -49.1926];
    if (state.mapInstance) {
        state.mapInstance.remove();
        state.mapInstance = null;
    }
    const map = L.map("city-map", { scrollWheelZoom: true }).setView(center, payload.zoom || 13);
    state.mapInstance = map;
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19,
        attribution: "&copy; OpenStreetMap"
    }).addTo(map);

    (payload.riskAreas || []).forEach(area => {
        try {
            const geometry = typeof area.geoJson === "string" ? JSON.parse(area.geoJson) : area.geoJson;
            const layer = L.geoJSON(geometry, {
                style: {
                    color: area.kind === "Deslizamento" ? "#b45309" : "#dc2626",
                    weight: 2,
                    fillColor: area.kind === "Deslizamento" ? "#f59e0b" : "#ef4444",
                    fillOpacity: 0.28
                }
            }).addTo(map);
            layer.bindPopup(`<strong>${escape(area.name)}</strong><br>${escape(area.kind)}`);
        } catch { /* ignore invalid geojson */ }
    });

    const cityName = (payload.city || "Pinhais").toLowerCase();
    const cityShelters = (payload.shelters || []).filter(s => !s.city || String(s.city).toLowerCase() === cityName);
    const cluster = L.markerClusterGroup ? L.markerClusterGroup() : null;
    const markers = [];
    cityShelters.forEach(shelter => {
        if (shelter.latitude == null || shelter.longitude == null) return;
        const marker = L.marker([shelter.latitude, shelter.longitude], { icon: shelterIcon(shelter.phase, shelter.isRiskArea) });
        marker.bindPopup(shelterPopup(shelter), { maxWidth: 320, minWidth: 240 });
        markers.push(marker);
        if (cluster) cluster.addLayer(marker);
        else marker.addTo(map);
    });
    if (cluster) map.addLayer(cluster);
    if (markers.length) {
        const group = L.featureGroup(markers);
        map.fitBounds(group.getBounds().pad(0.25));
    }
    setTimeout(() => map.invalidateSize(), 80);
    const missing = cityShelters.filter(s => s.latitude == null || s.longitude == null).length;
    document.querySelector("#map-note").textContent = missing
        ? `${markers.length} abrigo(s) em ${payload.city} · ${missing} sem coordenadas (edite o cadastro ou use “Localizar endereço”).`
        : `${markers.length} abrigo(s) em ${payload.city} · ${(payload.riskAreas || []).length} área(s) de risco.`;
}

function shelterIcon(phase, isRisk) {
    const color = phase === "Ativo" ? "#047857" : phase === "Planejado" ? "#2563eb" : phase === "Desativado" ? "#64748b" : "#b45309";
    const border = isRisk ? "#dc2626" : "#fff";
    return L.divIcon({
        className: "shelter-pin",
        html: `<span style="background:${color};border-color:${border}"></span>`,
        iconSize: [22, 22],
        iconAnchor: [11, 11],
        popupAnchor: [0, -10]
    });
}

function shelterPopup(shelter) {
    const croqui = shelter.floorPlanPath
        ? (/\.pdf$/i.test(shelter.floorPlanPath)
            ? `<p><a href="${escape(shelter.floorPlanPath)}" target="_blank" rel="noopener">Abrir planta (PDF)</a></p>`
            : `<img class="croqui-preview" src="${escape(shelter.floorPlanPath)}" alt="Croqui de ${escape(shelter.name)}">`)
        : schematicFloorPlan(shelter.layout);
    return `<div class="map-popup">
        <strong>${escape(shelter.name)}</strong>
        <p>${escape(shelter.typeName || "")} · ${phaseName(shelter.phase)} · ${shelter.currentOccupancy}/${shelter.maxCapacity}</p>
        <p>${escape(shelter.address || "Sem endereço")} · ${escape(shelter.district || "")}</p>
        <p class="${shelter.isRiskArea ? "warn" : "ok"}">${shelter.isRiskArea ? "Em área de risco" : "Fora de área de risco"}</p>
        <h4>Croqui / planta</h4>
        ${croqui}
    </div>`;
}

function schematicFloorPlan(layout) {
    if (!layout) return "<p class=\"hint\">Sem croqui anexado e sem layout de salas.</p>";
    const rooms = [
        ["Recepção", layout.roomReception],
        ["Alojamento", layout.roomDormitory],
        ["Refeitório", layout.roomDining],
        ["Saúde", layout.roomHealth],
        ["Estoque", layout.roomStorage],
        ["Recreação", layout.roomRecreation]
    ].filter(([, n]) => Number(n) > 0);
    if (!rooms.length) return "<p class=\"hint\">Sem croqui anexado. Cadastre as salas do abrigo para gerar a planta esquemática.</p>";
    const cells = rooms.map(([label, n], i) => {
        const x = (i % 3) * 70 + 8;
        const y = Math.floor(i / 3) * 54 + 8;
        return `<rect x="${x}" y="${y}" width="64" height="46" rx="6" fill="#dbeafe" stroke="#2563eb"/>
            <text x="${x + 32}" y="${y + 20}" text-anchor="middle" font-size="9" fill="#1e3a8a">${label}</text>
            <text x="${x + 32}" y="${y + 34}" text-anchor="middle" font-size="10" font-weight="700" fill="#1e3a8a">×${n}</text>`;
    }).join("");
    const height = Math.ceil(rooms.length / 3) * 54 + 12;
    return `<svg class="croqui-svg" viewBox="0 0 220 ${height}" role="img" aria-label="Planta esquemática">${cells}</svg>
        <p class=\"hint\">Planta esquemática a partir das salas. Anexe um croqui real no cadastro do abrigo.</p>`;
}

function renderSupplies() {
    const current = state.supplies.find(item => item.id === state.supplyEdit);
    document.querySelector("#subtitle").textContent = "Cadastro de mantimentos";
    view.innerHTML = `
        <form id="supply-form" class="panel grid">
            <h1>${current ? "Editar mantimento" : "Cadastrar mantimento"}</h1>
            <div class="row">${field("name", "Nome", current?.name || "")}${field("barcode", "Código", current?.barcode || "")}</div>
            <div class="row">${field("unit", "Unidade", current?.unit || "un")}${field("category", "Categoria", current?.category || "Alimento")}</div>
            <div class="actions"><button class="primary" type="submit">${current ? "Atualizar mantimento" : "Salvar mantimento"}</button>${current ? `<button class="ghost" id="cancel-supply" type="button">Cancelar edição</button>` : ""}</div>
        </form>
        <div class="list">${state.supplies.map(item => `<article class="item"><strong>${escape(item.name)}</strong><p>${escape(item.category)} · ${escape(item.unit)} · código ${escape(item.barcode)}</p><div class="actions"><button class="ghost edit-supply" type="button" data-id="${item.id}">Editar</button></div></article>`).join("")}</div>`;
    document.querySelector("#supply-form").addEventListener("submit", async event => {
        event.preventDefault();
        const payload = Object.fromEntries(new FormData(event.target));
        try {
            if (state.supplyEdit) {
                await api("/mantimentos/" + state.supplyEdit, { method: "PUT", body: JSON.stringify(payload) });
                state.supplyEdit = null;
                say("Mantimento atualizado.");
            } else {
                await api("/mantimentos", { method: "POST", body: JSON.stringify(payload) });
                say("Mantimento cadastrado.");
            }
        } catch (error) {
            if (offline(error)) {
                const items = queue();
                items.push({ idempotencyKey: crypto.randomUUID(), entity: "CatalogItem", entityId: crypto.randomUUID(), supply: payload });
                saveQueue(items);
                say("Sem base. O mantimento ficou na fila do aparelho.");
            } else { say(error.message); return; }
        }
        open("mantimentos");
    });
    document.querySelector("#cancel-supply")?.addEventListener("click", () => { state.supplyEdit = null; open("mantimentos"); });
    document.querySelectorAll(".edit-supply").forEach(button => button.addEventListener("click", () => { state.supplyEdit = button.dataset.id; open("mantimentos"); }));
}

async function renderStock() {
    document.querySelector("#subtitle").textContent = "Entrada e saída de estoque";
    if (!state.shelterId && state.shelters[0]) state.shelterId = state.shelters[0].id;
    state.stock = state.online && state.shelterId ? await api("/estoque?shelterId=" + state.shelterId).catch(() => []) : [];
    view.innerHTML = `
        <form id="stock-form" class="panel grid">
            <h1>Movimentar estoque</h1>
            <label>Abrigo<select name="shelterId">${state.shelters.map(s => `<option value="${s.id}" ${s.id === state.shelterId ? "selected" : ""}>${escape(s.name)}</option>`).join("")}</select></label>
            <label>Mantimento<select name="catalogItemId">${state.supplies.map(s => `<option value="${s.id}">${escape(s.name)}</option>`).join("")}</select></label>
            <div class="row">${field("quantity", "Quantidade", "1", "number")}${field("minimumThreshold", "Mínimo", "0", "number")}</div>
            <label>Movimento<select name="inbound"><option value="true">Entrada</option><option value="false">Saída</option></select></label>
            ${field("reason", "Motivo", "Recebimento")}
            <p id="stock-alert" class="alert" hidden></p>
            <button class="primary" type="submit">Lançar</button>
        </form>
        <div class="list">${state.stock.map(item => `<article class="item"><strong>${escape(item.name)}</strong><p>${item.quantity} ${escape(item.unit)} · código ${escape(item.barcode || "")} · mínimo ${item.minimumThreshold}</p>${item.quantity <= item.minimumThreshold ? `<p class="warn">Abaixo do mínimo</p>` : `<p class="ok">Ok</p>`}</article>`).join("") || "<p>Sem saldo neste abrigo.</p>"}</div>`;
    document.querySelector("[name=shelterId]").addEventListener("change", event => { state.shelterId = event.target.value; renderStock(); });
    document.querySelector("#stock-form").addEventListener("submit", async event => {
        event.preventDefault();
        const form = new FormData(event.target);
        const payload = { shelterId: form.get("shelterId"), catalogItemId: form.get("catalogItemId"), quantity: Number(form.get("quantity")), inbound: form.get("inbound") === "true", minimumThreshold: Number(form.get("minimumThreshold")), reason: form.get("reason") };
        const alert = event.target.querySelector("#stock-alert");
        const current = state.stock.find(item => item.catalogItemId === payload.catalogItemId);
        const balance = current ? current.quantity : 0;
        if (!payload.inbound && payload.quantity > balance) {
            alert.hidden = false;
            alert.textContent = `Saída recusada: o saldo é ${balance} e a saída pedida é ${payload.quantity}.`;
            return;
        }
        try {
            await api("/estoque", { method: "POST", body: JSON.stringify(payload) });
            say("Estoque atualizado na base.");
            state.shelterId = payload.shelterId;
            open("estoque");
        } catch (error) {
            alert.hidden = false;
            alert.textContent = error.message;
        }
    });
}

function renderSupporters() {
    document.querySelector("#subtitle").textContent = "Defesa Civil, SUAS, saúde e parceiros";
    const kinds = ["Defesa Civil", "Assistência Social", "Saúde", "Educação", "OSC/ONG", "Organismo internacional", "Empresa", "Comunidade/voluntariado"];
    view.innerHTML = `
        <form id="supporter-form" class="panel grid">
            <h1>Cadastrar apoiador</h1>
            <div class="row">${field("name", "Nome")}<label>Tipo<select name="kind">${kinds.map(kind => `<option>${kind}</option>`).join("")}</select></label></div>
            <div class="row">${field("contactName", "Contato")}${field("phone", "Telefone", "", "tel")}</div>
            ${field("supportOffered", "Apoio oferecido", "Cestas, transporte ou equipe")}
            <button class="primary" type="submit">Salvar apoiador</button>
        </form>
        <div class="list">${state.supporters.map(item => `<article class="item"><strong>${escape(item.name)}</strong> <span class="tag">${escape(item.kind)}</span><p>${escape(item.contactName)} ${escape(item.phone)}</p><p>${escape(item.supportOffered)}</p></article>`).join("") || "<p>Nenhum apoiador cadastrado.</p>"}</div>`;
    document.querySelector("#supporter-form").addEventListener("submit", async event => {
        event.preventDefault();
        const payload = Object.fromEntries(new FormData(event.target));
        try {
            await api("/apoiadores", { method: "POST", body: JSON.stringify(payload) });
            say("Apoiador cadastrado.");
        } catch (error) {
            if (offline(error)) {
                const items = queue();
                items.push({ idempotencyKey: crypto.randomUUID(), entity: "Supporter", entityId: crypto.randomUUID(), supporter: payload });
                saveQueue(items);
                say("Sem base. O apoiador ficou na fila do aparelho.");
            } else { say(error.message); return; }
        }
        open("apoiadores");
    });
}

async function renderField() {
    if (!can("canUseField") && !can("canManageShelters")) {
        view.innerHTML = `<section class="panel"><h1>Sem permissão</h1><p>Peça ao administrador o acesso à operação de campo.</p></section>`;
        return;
    }
    document.querySelector("#subtitle").textContent = `Campo · ${orgSelect.value}`;
    const ativos = state.shelters.filter(s => s.phase === "Ativo" || s.phase === "Planejado" || s.phase === "PreCadastro");
    if (!state.fieldShelterId && ativos.length) state.fieldShelterId = ativos[0].id;
    const shelter = state.shelters.find(s => s.id === state.fieldShelterId);
    if (state.online && shelter) {
        try {
            const [families, kits, team, occurrences, referrals, deliveries, lessons, transition] = await Promise.all([
                api(`/abrigos/${shelter.id}/familias`),
                api("/kits"),
                api(`/abrigos/${shelter.id}/equipe`),
                api(`/abrigos/${shelter.id}/ocorrencias`),
                api(`/abrigos/${shelter.id}/encaminhamentos`),
                api(`/abrigos/${shelter.id}/kits/entregas`),
                api(`/abrigos/${shelter.id}/licoes`),
                api(`/abrigos/${shelter.id}/transicao`).catch(() => null)
            ]);
            state.families = families;
            state.kits = kits;
            state.team = team;
            state.occurrences = occurrences;
            state.referrals = referrals;
            state.deliveries = deliveries;
            state.lessons = lessons;
            state.transition = transition;
        } catch (error) {
            say(error.message);
        }
    }
    const items = queue();
    const tabs = [
        ["familias", "Famílias"],
        ["kits", "Kits"],
        ["equipe", "Equipe"],
        ["ocorrencias", "Ocorrências"],
        ["busca", "Busca"],
        ["ciclo", "Ciclo"],
        ["fila", "Fila"]
    ];
    view.innerHTML = `
        <section class="panel">
            <h1>Operação de campo</h1>
            <p>Acolhimento, kits, equipe, ocorrências, busca e ciclo do abrigo no mesmo aparelho.</p>
            <label>Abrigo
                <select id="field-shelter">
                    ${ativos.map(s => `<option value="${s.id}" ${s.id === state.fieldShelterId ? "selected" : ""}>${escape(s.name)} · ${phaseName(s.phase)} · ${s.currentOccupancy}/${s.maxCapacity}</option>`).join("") || "<option value=\"\">Cadastre um abrigo primeiro</option>"}
                </select>
            </label>
            <div class="admin-tabs field-tabs">
                ${tabs.map(([id, label]) => `<button type="button" class="${state.fieldTab === id ? "primary" : "ghost"}" data-field="${id}">${label}</button>`).join("")}
            </div>
            ${shelter ? fieldTabMarkup(shelter, items) : "<p>Nenhum abrigo disponível.</p>"}
        </section>`;
    document.querySelector("#field-shelter")?.addEventListener("change", event => {
        state.fieldShelterId = event.target.value;
        state.report = null;
        state.searchHits = null;
        open("campo");
    });
    document.querySelectorAll("[data-field]").forEach(button => button.addEventListener("click", () => {
        state.fieldTab = button.dataset.field;
        open("campo");
    }));
    bindFieldEvents(shelter);
}

function fieldTabMarkup(shelter, items) {
    if (state.fieldTab === "familias") return familiesMarkup(shelter);
    if (state.fieldTab === "kits") return kitsMarkup(shelter);
    if (state.fieldTab === "equipe") return teamMarkup(shelter);
    if (state.fieldTab === "ocorrencias") return occurrencesMarkup(shelter);
    if (state.fieldTab === "busca") return searchMarkup();
    if (state.fieldTab === "ciclo") return cycleMarkup(shelter);
    return queueMarkup(items);
}

function familiesMarkup(shelter) {
    const active = (state.families || []).filter(h => !h.leftAt);
    const members = state.memberDraft.length ? state.memberDraft : [{ fullName: "", documentNumber: "", ageYears: "", flags: [] }];
    return `
        <h2>Acolher família</h2>
        <form id="admit-form" class="grid">
            <div class="row">
                ${field("name", "Nome da família")}
                ${field("petCount", "Pets", "0", "number")}
            </div>
            <label class="check"><input type="checkbox" name="consentRecorded" required> Consentimento registrado</label>
            <label class="check"><input type="checkbox" name="needsAccessibleArea"> Precisa de área acessível</label>
            <div id="members-box" class="list">
                ${members.map((m, i) => memberRow(m, i)).join("")}
            </div>
            <div class="actions">
                <button type="button" class="ghost" id="add-member">+ Pessoa</button>
                <button class="primary" type="submit">Acolher</button>
            </div>
        </form>
        <h2>Famílias no abrigo</h2>
        <div class="list">${active.map(h => `
            <article class="item">
                <strong>${escape(h.name)}</strong>
                <p>${h.members.length} pessoa(s) · pets ${h.petCount} · desde ${new Date(h.admittedAt).toLocaleString("pt-BR")}</p>
                <p>${h.members.map(m => `${escape(m.fullName)}${m.prioritySummary && m.prioritySummary !== "Sem prioridade específica" ? ` (${escape(m.prioritySummary)})` : ""}`).join(" · ")}</p>
                <form class="row discharge-form" data-id="${h.id}">
                    <label>Destino habitacional
                        <select name="housingDestination">
                            <option value="RetornoMoradia">Retorno à moradia</option>
                            <option value="AluguelSocial">Aluguel social / reparo</option>
                            <option value="Reassentamento">Reassentamento / interiorização</option>
                            <option value="Transferencia">Transferência</option>
                            <option value="AindaAguardando">Ainda aguarda solução</option>
                        </select>
                    </label>
                    <label>Observação da saída<input name="exitPath" placeholder="Opcional"></label>
                    <div class="actions"><button class="ghost" type="submit">Registrar saída</button></div>
                </form>
            </article>`).join("") || "<p>Nenhuma família acolhida.</p>"}</div>`;
}

function memberRow(m, i) {
    return `<article class="item member-row" data-i="${i}">
        <div class="row">
            <label>Nome<input name="fullName" value="${escape(m.fullName || "")}" required></label>
            <label>Documento<input name="documentNumber" value="${escape(m.documentNumber || "")}"></label>
            <label>Idade<input name="ageYears" type="number" min="0" value="${escape(m.ageYears ?? "")}"></label>
        </div>
        <div class="perm-grid">
            ${[["isPcd","PcD"],["isPregnant","Gestante"],["isLactating","Lactante"],["isInfant","Lactente"],["isAdolescent","Adolescente"],["hasChronicCondition","Crônico"],["needsControlledMedication","Medicação"]].map(([k,l]) =>
                `<label class="check"><input type="checkbox" name="${k}" ${m[k] ? "checked" : ""}> ${l}</label>`).join("")}
        </div>
    </article>`;
}

function kitsMarkup(shelter) {
    return `
        <h2>Entregar kit</h2>
        <form id="kit-form" class="row">
            <label>Kit<select name="kitId" required>${(state.kits || []).map(k => `<option value="${k.id}">${escape(k.name)}</option>`).join("") || "<option value=\"\">Sem kits</option>"}</select></label>
            <label>Família<input name="familyName" list="family-names" required></label>
            <datalist id="family-names">${(state.families || []).filter(h => !h.leftAt).map(h => `<option value="${escape(h.name)}"></option>`).join("")}</datalist>
            <div class="actions"><button class="primary" type="submit">Entregar</button></div>
        </form>
        <h2>Últimas entregas</h2>
        <div class="list">${(state.deliveries || []).map(d => `<article class="item"><strong>${escape(d.familyName)}</strong><p>${new Date(d.deliveredAt).toLocaleString("pt-BR")}</p></article>`).join("") || "<p>Nenhuma entrega.</p>"}</div>`;
}

function teamMarkup() {
    const team = state.team?.team || [];
    const shifts = state.team?.shifts || [];
    return `
        <h2>Integrante da equipe</h2>
        <form id="team-form" class="row">
            ${field("fullName", "Nome")}
            ${field("role", "Função", "Voluntário")}
            <div class="actions"><button class="primary" type="submit">Incluir</button></div>
        </form>
        <h2>Turno</h2>
        <form id="shift-form" class="row">
            <label>Integrante<select name="teamMemberId" required>${team.map(t => `<option value="${t.id}">${escape(t.fullName)} · ${escape(t.role)}</option>`).join("") || "<option value=\"\">Cadastre a equipe</option>"}</select></label>
            <label>Início<input name="startsAt" type="datetime-local" required></label>
            <label>Fim<input name="endsAt" type="datetime-local" required></label>
            <div class="actions"><button class="primary" type="submit">Registrar turno</button></div>
        </form>
        <div class="list">
            ${team.map(t => `<article class="item"><strong>${escape(t.fullName)}</strong><p>${escape(t.role)}</p></article>`).join("") || "<p>Equipe vazia.</p>"}
            ${shifts.map(s => `<article class="item"><strong>Turno · ${escape(s.teamName)}</strong><p>${new Date(s.startsAt).toLocaleString("pt-BR")} → ${new Date(s.endsAt).toLocaleString("pt-BR")}</p></article>`).join("")}
        </div>`;
}

function occurrencesMarkup() {
    return `
        <h2>Ocorrência</h2>
        <form id="occ-form" class="grid">
            <div class="row">
                ${field("kind", "Tipo", "Geral")}
            </div>
            <label>Descrição<textarea name="description" required></textarea></label>
            <div class="actions"><button class="primary" type="submit">Registrar</button></div>
        </form>
        <h2>Encaminhamento</h2>
        <form id="ref-form" class="grid">
            <div class="row">
                <label>Pessoa (opcional)<select name="householdMemberId"><option value="">—</option>${(state.families || []).filter(h => !h.leftAt).flatMap(h => h.members.map(m => `<option value="${m.id}">${escape(m.fullName)} · ${escape(h.name)}</option>`)).join("")}</select></label>
                ${field("destination", "Destino")}
            </div>
            <label>Motivo<textarea name="reason" required></textarea></label>
            <div class="actions"><button class="primary" type="submit">Encaminhar</button></div>
        </form>
        <div class="list">
            ${(state.occurrences || []).map(o => `<article class="item"><strong>${escape(o.kind)}</strong><p>${escape(o.description)}</p><p>${new Date(o.occurredAt).toLocaleString("pt-BR")}</p></article>`).join("")}
            ${(state.referrals || []).map(r => `<article class="item"><strong>Encaminhamento · ${escape(r.destination)}</strong><p>${escape(r.reason)}</p></article>`).join("")}
        </div>`;
}

function searchMarkup() {
    const hits = state.searchHits?.results || [];
    return `
        <h2>Busca de pessoas</h2>
        <form id="search-form" class="row">
            <label>Nome ou documento<input name="query" required></label>
            <div class="actions"><button class="primary" type="submit">Buscar</button></div>
        </form>
        <div class="list">${hits.map(m => `<article class="item"><strong>${escape(m.fullName)}</strong><p>${escape(m.householdName)} · ${escape(m.documentNumber || "sem documento")} · ${escape(m.prioritySummary || "")}</p></article>`).join("") || (state.searchHits ? "<p>Nenhum resultado.</p>" : "")}</div>`;
}

function cycleMarkup(shelter) {
    const report = state.report;
    const t = state.transition || shelter.profile || {};
    const milestones = t.milestones || [];
    return `
        <h2>Ciclo do abrigo</h2>
        <p>Situação atual: <span class="tag">${phaseName(shelter.phase)}</span> · ocupação ${shelter.currentOccupancy}/${shelter.maxCapacity}</p>
        <div class="estimate">
            <p><strong>Cronômetro de ativação</strong></p>
            <p>Evento: ${t.eventStartedAt ? new Date(t.eventStartedAt).toLocaleString("pt-BR") : "não informado"} · ativação: ${t.activatedAt ? new Date(t.activatedAt).toLocaleString("pt-BR") : "ainda não"} · 1ª admissão: ${t.firstAdmissionAt ? new Date(t.firstAdmissionAt).toLocaleString("pt-BR") : "ainda não"}</p>
            <p>Meta ${t.activationTargetHours || 48} h${t.hoursToActivate != null ? ` · levou ${t.hoursToActivate} h ${t.activationWithinTarget ? "<span class=\"ok\">(dentro da meta)</span>" : "<span class=\"warn\">(acima da meta / ref. ~72 h)</span>"}` : ""}</p>
            <p>Desativação prevista: ${t.plannedDeactivationAt ? new Date(t.plannedDeactivationAt).toLocaleString("pt-BR") : "não informada"} · serviços ativos: ${t.servicesPercent ?? "—"}% · aguardando moradia: ${t.familiesWaitingHousing ?? 0}</p>
        </div>
        <h2>Marcos habitacionais</h2>
        <div class="list">${milestones.map(m => `<article class="item"><strong>${escape(m.code)}</strong> <span class="tag">${m.due ? "vencido" : "a vencer"}</span><p>${new Date(m.at).toLocaleDateString("pt-BR")} · ${m.waitingHousing} família(s) ainda aguardavam solução habitacional neste marco</p></article>`).join("") || "<p>Ative o abrigo e registre o evento para calcular T+30 / T+90 / T+180.</p>"}</div>
        <div class="actions" style="margin-top:12px">
            <button type="button" class="primary" id="activate-btn">Ativar</button>
            <button type="button" class="ghost" id="report-btn">Relatório operacional</button>
            <button type="button" class="ghost" id="transition-btn">Atualizar transição</button>
        </div>
        <form id="deactivate-form" class="grid" style="margin-top:12px">
            <label>Tipo da lição
                <select name="kind">
                    <option value="Licao">Lição aprendida</option>
                    <option value="BoaPratica">Boa prática</option>
                    <option value="Falha">Falha / ponto de atenção</option>
                </select>
            </label>
            <label>Registro para o próximo ciclo<textarea name="lesson" placeholder="Boas práticas, falhas e inventário final"></textarea></label>
            <div class="actions"><button class="ghost" type="submit">Desativar abrigo</button></div>
        </form>
        <form id="lesson-form" class="grid">
            <h2>Registrar lição sem desativar</h2>
            <label>Tipo
                <select name="kind">
                    <option value="Licao">Lição aprendida</option>
                    <option value="BoaPratica">Boa prática</option>
                    <option value="Falha">Falha / ponto de atenção</option>
                </select>
            </label>
            <label>Descrição<textarea name="note" required></textarea></label>
            <div class="actions"><button class="primary" type="submit">Salvar lição</button></div>
        </form>
        ${report ? `<div class="estimate"><strong>Relatório</strong><p>${escape(report.resumo)}</p>
            ${(report.gaps || []).filter(g => (g.shortfall ?? 0) > 0).length
                ? `<p class="warn">Lacunas: ${report.gaps.filter(g => (g.shortfall ?? 0) > 0).map(g => `${escape(g.item)} (−${g.shortfall})`).join(" · ")}</p>`
                : "<p class=\"ok\">Sem lacunas críticas no recorte atual.</p>"}
            <div class="actions"><button type="button" class="ghost" id="copy-report">Copiar JSON</button></div></div>` : ""}
        <h2>Lições aprendidas</h2>
        <div class="list">${(state.lessons || []).map(l => `<article class="item"><strong>${escape(lessonKindName(l.kind))}</strong> · ${new Date(l.createdAt).toLocaleString("pt-BR")}<p>${escape(l.note)}</p></article>`).join("") || "<p>Nenhuma lição registrada.</p>"}</div>`;
}

function lessonKindName(kind) {
    return { BoaPratica: "Boa prática", Falha: "Falha", Licao: "Lição" }[kind] || kind || "Lição";
}

function queueMarkup(items) {
    return `
        <h2>Fila deste aparelho</h2>
        <p>${state.online ? "A base está acessível." : "Sem alcance da base — as operações ficam neste aparelho."}</p>
        <p><strong>${items.length}</strong> operação(ões) aguardando.</p>
        ${state.syncNote ? `<p class="estimate">${escape(state.syncNote)}</p>` : ""}
        <div class="actions"><button class="primary" id="sync-now" type="button">Sincronizar agora</button></div>
        <div class="list">${items.map(item => `<article class="item"><strong>${escape(operationLabel(item))}</strong><p>Chave ${escape(item.idempotencyKey)}</p></article>`).join("") || "<p>Fila vazia.</p>"}</div>`;
}

function bindFieldEvents(shelter) {
    document.querySelector("#add-member")?.addEventListener("click", () => {
        const box = document.querySelector("#members-box");
        const i = box.querySelectorAll(".member-row").length;
        box.insertAdjacentHTML("beforeend", memberRow({}, i));
    });
    document.querySelector("#admit-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        if (!shelter) return;
        const form = event.target;
        const members = [...form.querySelectorAll(".member-row")].map(row => ({
            fullName: row.querySelector("[name=fullName]").value,
            documentNumber: row.querySelector("[name=documentNumber]").value || null,
            ageYears: row.querySelector("[name=ageYears]").value ? Number(row.querySelector("[name=ageYears]").value) : null,
            isPcd: row.querySelector("[name=isPcd]").checked,
            isPregnant: row.querySelector("[name=isPregnant]").checked,
            isLactating: row.querySelector("[name=isLactating]").checked,
            isInfant: row.querySelector("[name=isInfant]").checked,
            isAdolescent: row.querySelector("[name=isAdolescent]").checked,
            hasChronicCondition: row.querySelector("[name=hasChronicCondition]").checked,
            needsControlledMedication: row.querySelector("[name=needsControlledMedication]").checked
        }));
        const payload = {
            name: form.name.value,
            consentRecorded: form.consentRecorded.checked,
            petCount: Number(form.petCount.value || 0),
            needsAccessibleArea: form.needsAccessibleArea.checked,
            members
        };
        try {
            const result = await api(`/abrigos/${shelter.id}/familias`, { method: "POST", body: JSON.stringify(payload) });
            say(result.message || "Família acolhida.");
            state.memberDraft = [];
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({
                    idempotencyKey: crypto.randomUUID(),
                    entity: "HouseholdAdmit",
                    entityId: crypto.randomUUID(),
                    admit: { shelterId: shelter.id, ...payload }
                });
                say("Sem base. O acolhimento ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    });
    document.querySelectorAll(".discharge-form").forEach(form => form.addEventListener("submit", async event => {
        event.preventDefault();
        const id = form.dataset.id;
        const exitPath = form.exitPath.value;
        const housingDestination = form.housingDestination.value;
        try {
            const result = await api(`/familias/${id}/saida`, { method: "POST", body: JSON.stringify({ exitPath, housingDestination }) });
            say(result.message || "Saída registrada.");
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({ idempotencyKey: crypto.randomUUID(), entity: "HouseholdDischarge", entityId: id, discharge: { householdId: id, exitPath, housingDestination } });
                say("Sem base. A saída ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    }));
    document.querySelector("#kit-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        try {
            const result = await api(`/abrigos/${shelter.id}/kits/entregar`, { method: "POST", body: JSON.stringify({ kitId: data.kitId, familyName: data.familyName }) });
            say(result.message || "Kit entregue.");
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({ idempotencyKey: crypto.randomUUID(), entity: "KitDelivery", entityId: crypto.randomUUID(), kitDelivery: { shelterId: shelter.id, kitId: data.kitId, familyName: data.familyName } });
                say("Sem base. A entrega ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    });
    document.querySelector("#team-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        try {
            await api(`/abrigos/${shelter.id}/equipe`, { method: "POST", body: JSON.stringify(data) });
            say("Integrante incluído.");
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({ idempotencyKey: crypto.randomUUID(), entity: "TeamMember", entityId: crypto.randomUUID(), team: { shelterId: shelter.id, fullName: data.fullName, role: data.role } });
                say("Sem base. A equipe ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    });
    document.querySelector("#shift-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        try {
            await api(`/equipe/${data.teamMemberId}/turnos`, { method: "POST", body: JSON.stringify({ startsAt: data.startsAt, endsAt: data.endsAt }) });
            say("Turno registrado.");
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#occ-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        try {
            await api(`/abrigos/${shelter.id}/ocorrencias`, { method: "POST", body: JSON.stringify(data) });
            say("Ocorrência registrada.");
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({ idempotencyKey: crypto.randomUUID(), entity: "Occurrence", entityId: crypto.randomUUID(), occurrence: { shelterId: shelter.id, kind: data.kind, description: data.description } });
                say("Sem base. A ocorrência ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    });
    document.querySelector("#ref-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(event.target));
        const payload = {
            householdMemberId: data.householdMemberId || null,
            destination: data.destination,
            reason: data.reason
        };
        try {
            await api(`/abrigos/${shelter.id}/encaminhamentos`, { method: "POST", body: JSON.stringify(payload) });
            say("Encaminhamento registrado.");
            open("campo");
        } catch (error) {
            if (offline(error)) {
                enqueue({ idempotencyKey: crypto.randomUUID(), entity: "Referral", entityId: crypto.randomUUID(), referral: { shelterId: shelter.id, ...payload } });
                say("Sem base. O encaminhamento ficou na fila.");
                open("campo");
            } else say(error.message);
        }
    });
    document.querySelector("#search-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        const query = event.target.query.value;
        try {
            state.searchHits = await api(`/abrigos/${shelter.id}/busca`, { method: "POST", body: JSON.stringify({ query }) });
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#activate-btn")?.addEventListener("click", async () => {
        try {
            const result = await api(`/abrigos/${shelter.id}/ativar`, { method: "POST", body: "{}" });
            say(result.message || "Abrigo ativado.");
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#deactivate-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        try {
            const result = await api(`/abrigos/${shelter.id}/desativar`, { method: "POST", body: JSON.stringify({ lesson: event.target.lesson.value, kind: event.target.kind.value }) });
            say(result.message || "Abrigo desativado.");
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#lesson-form")?.addEventListener("submit", async event => {
        event.preventDefault();
        try {
            await api(`/abrigos/${shelter.id}/licoes`, { method: "POST", body: JSON.stringify({ note: event.target.note.value, kind: event.target.kind.value }) });
            say("Lição registrada.");
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#report-btn")?.addEventListener("click", async () => {
        try {
            state.report = await api(`/abrigos/${shelter.id}/relatorio`);
            state.transition = state.report.transicao || state.transition;
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#transition-btn")?.addEventListener("click", async () => {
        try {
            state.transition = await api(`/abrigos/${shelter.id}/transicao`);
            say("Transição habitacional atualizada.");
            open("campo");
        } catch (error) { say(error.message); }
    });
    document.querySelector("#copy-report")?.addEventListener("click", async () => {
        if (!state.report?.json) return;
        await navigator.clipboard.writeText(state.report.json);
        say("JSON do relatório copiado.");
    });
    document.querySelector("#sync-now")?.addEventListener("click", async () => {
        try {
            await syncQueue();
            say(state.syncNote || (queue().length ? "Ainda há itens na fila." : "Fila sincronizada."));
        } catch { say("A base não respondeu."); }
        open("campo");
    });
}

function enqueue(item) {
    const items = queue();
    items.push(item);
    saveQueue(items);
}

function operationLabel(item) {
    const kind = {
        Shelter: "Pré-cadastro de abrigo",
        CatalogItem: "Mantimento",
        Supporter: "Apoiador",
        Municipality: "Parâmetros do município",
        HouseholdAdmit: "Acolhimento",
        HouseholdDischarge: "Saída de família",
        Occurrence: "Ocorrência",
        Referral: "Encaminhamento",
        TeamMember: "Equipe",
        KitDelivery: "Entrega de kit",
        ShelterInspection: "Vistoria de abrigo"
    }[item.entity] || item.entity;
    const name = item.shelter?.name || item.supply?.name || item.supporter?.name || item.municipality?.name
        || item.admit?.name || item.discharge?.exitPath || item.occurrence?.kind || item.referral?.destination
        || item.team?.fullName || item.kitDelivery?.familyName || "";
    return name ? `${kind} · ${name}` : kind;
}

function phaseOptions(selected) {
    return [["PreCadastro", "Pré-cadastro"], ["EmVistoria", "Em vistoria"], ["Planejado", "Planejado"], ["Apto", "Apto / liberado"], ["Ativo", "Ativo"], ["Desativado", "Desativado"]]
        .map(([value, label]) => `<option value="${value}" ${value === selected ? "selected" : ""}>${label}</option>`).join("");
}

function phaseName(phase) {
    return { PreCadastro: "pré-cadastro", EmVistoria: "em vistoria", Planejado: "planejado", Apto: "apto", Ativo: "ativo", Desativado: "desativado" }[phase] || phase;
}

async function renderAdmin() {
    if (!can("canManageUsers")) {
        view.innerHTML = `<section class="panel"><h1>Sem permissão</h1><p>Peça ao administrador o acesso à gestão de usuários.</p></section>`;
        return;
    }
    document.querySelector("#subtitle").textContent = "Administração de acessos";
    try {
        [state.profiles, state.users] = await Promise.all([api("/perfis"), api("/usuarios")]);
    } catch (error) {
        say(error.message);
        return;
    }
    const profile = state.profiles.find(item => item.id === state.profileEdit);
    const user = state.users.find(item => item.id === state.userEdit);
    view.innerHTML = `
        <section class="panel">
            <h1>Área do administrador</h1>
            <p>Defina os perfis de acesso e liberação de cada usuário.</p>
            <div class="admin-tabs">
                <button type="button" class="${state.adminTab === "usuarios" ? "primary" : "ghost"}" data-admin="usuarios">Usuários</button>
                <button type="button" class="${state.adminTab === "perfis" ? "primary" : "ghost"}" data-admin="perfis">Perfis e permissões</button>
            </div>
            ${state.adminTab === "usuarios" ? userAdminMarkup(user) : profileAdminMarkup(profile)}
        </section>`;
    document.querySelectorAll("[data-admin]").forEach(button => button.addEventListener("click", () => {
        state.adminTab = button.dataset.admin;
        state.userEdit = null;
        state.profileEdit = null;
        open("admin");
    }));
    document.querySelector("#user-form")?.addEventListener("submit", saveUser);
    document.querySelector("#profile-form")?.addEventListener("submit", saveProfile);
    document.querySelector("#cancel-user")?.addEventListener("click", () => { state.userEdit = null; open("admin"); });
    document.querySelector("#cancel-profile")?.addEventListener("click", () => { state.profileEdit = null; open("admin"); });
    document.querySelectorAll(".edit-user").forEach(button => button.addEventListener("click", () => { state.userEdit = button.dataset.id; open("admin"); }));
    document.querySelectorAll(".edit-profile").forEach(button => button.addEventListener("click", () => { state.profileEdit = button.dataset.id; open("admin"); }));
}

function userAdminMarkup(user) {
    return `
        <form id="user-form" class="grid">
            <h2>${user ? "Editar usuário" : "Novo usuário"}</h2>
            <div class="row">${field("name", "Nome", user?.name || "")}${field("login", "Login", user?.login || "")}</div>
            <div class="row">${field("password", user ? "Nova senha (opcional)" : "Senha", "", "password")}
                <label>Órgão<select name="organ">${organs.map(item => `<option ${item === (user?.organ || orgSelect.value) ? "selected" : ""}>${item}</option>`).join("")}</select></label>
            </div>
            <label>Perfil de acesso<select name="accessProfileId" required>${state.profiles.filter(p => p.isActive || p.id === user?.accessProfileId).map(p => `<option value="${p.id}" ${p.id === user?.accessProfileId ? "selected" : ""}>${escape(p.name)}</option>`).join("")}</select></label>
            <label class="check"><input type="checkbox" name="isActive" ${user ? (user.isActive ? "checked" : "") : "checked"}> Usuário ativo</label>
            <div class="actions"><button class="primary" type="submit">${user ? "Atualizar usuário" : "Cadastrar usuário"}</button>${user ? `<button class="ghost" id="cancel-user" type="button">Cancelar</button>` : ""}</div>
        </form>
        <div class="list">${state.users.map(item => `<article class="item"><strong>${escape(item.name)}</strong> <span class="tag">${escape(item.profileName || "sem perfil")}</span><p>${escape(item.login)} · ${escape(item.organ)} · ${item.isActive ? "ativo" : "inativo"}</p><div class="actions"><button class="ghost edit-user" type="button" data-id="${item.id}">Editar</button></div></article>`).join("")}</div>`;
}

function profileAdminMarkup(profile) {
    const flags = [
        ["canManageUsers", "Administrar usuários e perfis"],
        ["canManageMunicipality", "Parâmetros do município"],
        ["canManageShelters", "Cadastro de abrigos"],
        ["canManageSupporters", "Cadastro de apoiadores"],
        ["canManageSupplies", "Cadastro de mantimentos"],
        ["canManageStock", "Movimentar estoque"],
        ["canUseField", "Operação de campo / sincronização"]
    ];
    return `
        <form id="profile-form" class="grid">
            <h2>${profile ? "Editar perfil" : "Novo perfil"}</h2>
            <div class="row">${field("name", "Nome do perfil", profile?.name || "")}${field("description", "Descrição", profile?.description || "")}</div>
            <div class="perm-grid">${flags.map(([key, label]) => `<label class="check"><input type="checkbox" name="${key}" ${profile?.[key] ? "checked" : ""}> ${label}</label>`).join("")}</div>
            <label class="check"><input type="checkbox" name="isActive" ${profile ? (profile.isActive ? "checked" : "") : "checked"}> Perfil ativo</label>
            <div class="actions"><button class="primary" type="submit">${profile ? "Atualizar perfil" : "Cadastrar perfil"}</button>${profile ? `<button class="ghost" id="cancel-profile" type="button">Cancelar</button>` : ""}</div>
        </form>
        <div class="list">${state.profiles.map(item => `<article class="item"><strong>${escape(item.name)}</strong> <span class="tag">${item.isActive ? "ativo" : "inativo"}</span><p>${escape(item.description)}</p><p>${permissionSummary(item)}</p><div class="actions"><button class="ghost edit-profile" type="button" data-id="${item.id}">Editar permissões</button></div></article>`).join("")}</div>`;
}

function permissionSummary(profile) {
    const labels = [];
    if (profile.canManageUsers) labels.push("admin");
    if (profile.canManageMunicipality) labels.push("município");
    if (profile.canManageShelters) labels.push("abrigos");
    if (profile.canManageSupporters) labels.push("apoiadores");
    if (profile.canManageSupplies) labels.push("mantimentos");
    if (profile.canManageStock) labels.push("estoque");
    if (profile.canUseField) labels.push("campo");
    return labels.length ? labels.join(" · ") : "sem permissões";
}

async function saveUser(event) {
    event.preventDefault();
    const form = new FormData(event.target);
    const payload = {
        name: form.get("name"),
        login: form.get("login"),
        password: form.get("password") || null,
        organ: form.get("organ"),
        accessProfileId: form.get("accessProfileId"),
        isActive: form.get("isActive") === "on"
    };
    try {
        if (state.userEdit) await api("/usuarios/" + state.userEdit, { method: "PUT", body: JSON.stringify(payload) });
        else await api("/usuarios", { method: "POST", body: JSON.stringify(payload) });
        state.userEdit = null;
        say("Usuário salvo.");
        open("admin");
    } catch (error) { say(error.message); }
}

async function saveProfile(event) {
    event.preventDefault();
    const form = new FormData(event.target);
    const payload = {
        name: form.get("name"),
        description: form.get("description"),
        canManageUsers: form.get("canManageUsers") === "on",
        canManageMunicipality: form.get("canManageMunicipality") === "on",
        canManageShelters: form.get("canManageShelters") === "on",
        canManageSupporters: form.get("canManageSupporters") === "on",
        canManageSupplies: form.get("canManageSupplies") === "on",
        canManageStock: form.get("canManageStock") === "on",
        canUseField: form.get("canUseField") === "on",
        isActive: form.get("isActive") === "on"
    };
    try {
        if (state.profileEdit) await api("/perfis/" + state.profileEdit, { method: "PUT", body: JSON.stringify(payload) });
        else await api("/perfis", { method: "POST", body: JSON.stringify(payload) });
        state.profileEdit = null;
        const me = await api("/auth/me");
        state.session = me;
        state.permissions = me.permissions;
        applyMenuPermissions();
        say("Perfil e permissões salvos.");
        open("admin");
    } catch (error) { say(error.message); }
}

const installDismissKey = "redeabrigo-install-dismiss";
let deferredInstall = null;

function setupPwa() {
    if ("serviceWorker" in navigator) {
        navigator.serviceWorker.register("/sw.js").catch(() => {});
    }

    const banner = document.querySelector("#install-banner");
    const installBtn = document.querySelector("#install-btn");
    const dismissBtn = document.querySelector("#install-dismiss");
    if (!banner || !installBtn || !dismissBtn) return;

    window.addEventListener("beforeinstallprompt", event => {
        event.preventDefault();
        deferredInstall = event;
        if (!localStorage.getItem(installDismissKey)) banner.hidden = false;
    });

    window.addEventListener("appinstalled", () => {
        deferredInstall = null;
        banner.hidden = true;
        localStorage.removeItem(installDismissKey);
        say("RedeAbrigo instalado neste aparelho.");
    });

    installBtn.addEventListener("click", async () => {
        if (!deferredInstall) return;
        deferredInstall.prompt();
        const choice = await deferredInstall.userChoice;
        deferredInstall = null;
        banner.hidden = true;
        if (choice.outcome === "accepted") say("Instalação iniciada.");
    });

    dismissBtn.addEventListener("click", () => {
        banner.hidden = true;
        localStorage.setItem(installDismissKey, "1");
    });
}

setupPwa();
bootstrap();
