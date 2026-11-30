(function () {
    "use strict";

    function escapeHtml(text) {
        if (!text) return "";
        const div = document.createElement("div");
        div.textContent = text;
        return div.innerHTML;
    }

    // =========================================================================
    // 1. Verificación no bloqueante de teléfono compartido (Create / Edit)
    // =========================================================================
    const telInput = document.getElementById("cli-input-telefono");
    const telAlertBox = document.getElementById("cli-tel-coincidencia-box");
    const telListContainer = document.getElementById("cli-tel-coincidencias-lista");
    const telConfirmCheck = document.getElementById("cli-confirm-tel-compartido");

    if (telInput && telAlertBox && telListContainer && telConfirmCheck) {
        const excluirIdAttr = telInput.getAttribute("data-excluir-id");
        const excluirId = excluirIdAttr ? parseInt(excluirIdAttr, 10) : 0;
        const telOriginal = (telInput.getAttribute("data-original-tel") || "").replace(/\D/g, "");
        let timerTel = null;

        async function verificarTelefonoAsync() {
            const valor = (telInput.value || "").trim();
            const digitos = valor.replace(/\D/g, "");

            if (digitos.length < 6) {
                telAlertBox.classList.add("d-none");
                telListContainer.innerHTML = "";
                telConfirmCheck.checked = false;
                return;
            }

            if (excluirId > 0 && telOriginal && digitos === telOriginal) {
                telAlertBox.classList.add("d-none");
                telListContainer.innerHTML = "";
                return;
            }

            try {
                const url = `/Clientes/VerificarTelefono?telefono=${encodeURIComponent(valor)}${excluirId > 0 ? `&excluirId=${excluirId}` : ""}`;
                const resp = await fetch(url, { headers: { "Accept": "application/json" } });
                if (!resp.ok) return;

                const data = await resp.json();
                if (data.hayCoincidencia && Array.isArray(data.coincidencias) && data.coincidencias.length > 0) {
                    telListContainer.innerHTML = data.coincidencias.map(c => {
                        const dniTxt = c.dni ? `DNI ${escapeHtml(c.dni)}` : "Sin DNI";
                        return `<li><strong>${escapeHtml(c.nombreCompleto)}</strong> (#${c.idCliente}) · ${dniTxt} · Estado: <span class="fw-semibold">${escapeHtml(c.estado)}</span></li>`;
                    }).join("");
                    telAlertBox.classList.remove("d-none");
                } else {
                    telAlertBox.classList.add("d-none");
                    telListContainer.innerHTML = "";
                }
            } catch {
                // La validación del servidor garantiza la advertencia aunque falle la consulta previa
            }
        }

        telInput.addEventListener("input", () => {
            if (telConfirmCheck) telConfirmCheck.checked = false;
            clearTimeout(timerTel);
            timerTel = setTimeout(verificarTelefonoAsync, 350);
        });

        telInput.addEventListener("blur", verificarTelefonoAsync);
    }

    // =========================================================================
    // 2. Modal de Resumen de Cambios antes de confirmar modificación (Edit)
    // =========================================================================
    const editForm = document.getElementById("cli-edit-form");
    const btnAbrirResumenEdit = document.getElementById("cli-btn-abrir-resumen");
    const modalResumenEl = document.getElementById("modalResumenCambiosCliente");
    const resumenBody = document.getElementById("cli-resumen-cambios-tbody");
    const resumenVacio = document.getElementById("cli-resumen-sin-cambios");
    const btnConfirmarEdit = document.getElementById("cli-btn-confirmar-edicion");

    if (editForm && btnAbrirResumenEdit && modalResumenEl && resumenBody && btnConfirmarEdit) {
        const campos = [
            { id: "cli-input-nombre", label: "Nombre", originalAttr: "data-original-val" },
            { id: "cli-input-apellido", label: "Apellido", originalAttr: "data-original-val" },
            { id: "cli-input-dni", label: "DNI", originalAttr: "data-original-val" },
            { id: "cli-input-telefono", label: "Teléfono", originalAttr: "data-original-val" },
            { id: "cli-input-email", label: "Correo electrónico", originalAttr: "data-original-val" },
            { id: "cli-input-fechanac", label: "Fecha de nacimiento", originalAttr: "data-original-val" }
        ];

        function formatearValor(val, esFecha) {
            const limpio = (val || "").trim();
            if (!limpio) return "Sin asignar";
            if (esFecha && /^\d{4}-\d{2}-\d{2}$/.test(limpio)) {
                const [y, m, d] = limpio.split("-");
                return `${d}/${m}/${y}`;
            }
            return limpio;
        }

        btnAbrirResumenEdit.addEventListener("click", () => {
            if (!editForm.reportValidity()) {
                return;
            }

            const cambios = [];
            for (const c of campos) {
                const el = document.getElementById(c.id);
                if (!el || el.disabled || el.readOnly) continue;

                const orig = (el.getAttribute(c.originalAttr) || "").trim();
                const nuevo = (el.value || "").trim();
                const esFecha = c.id === "cli-input-fechanac";

                if (orig !== nuevo) {
                    cambios.push({
                        label: c.label,
                        antes: formatearValor(orig, esFecha),
                        despues: formatearValor(nuevo, esFecha)
                    });
                }
            }

            if (cambios.length === 0) {
                resumenBody.innerHTML = "";
                if (resumenVacio) resumenVacio.classList.remove("d-none");
            } else {
                if (resumenVacio) resumenVacio.classList.add("d-none");
                resumenBody.innerHTML = cambios.map(ch => `
                    <tr>
                        <td class="fw-semibold">${escapeHtml(ch.label)}</td>
                        <td class="text-muted">${escapeHtml(ch.antes)}</td>
                        <td class="fw-bold text-primary">${escapeHtml(ch.despues)}</td>
                    </tr>`).join("");
            }

            const modal = bootstrap.Modal.getOrCreateInstance(modalResumenEl);
            modal.show();
        });

        btnConfirmarEdit.addEventListener("click", () => {
            editForm.submit();
        });
    }

    // =========================================================================
    // 3. Modal Dar de Baja Cliente (Index y Details)
    // =========================================================================
    const modalBajaEl = document.getElementById("modalDarDeBajaCliente");
    if (modalBajaEl) {
        const bajaNombreEl = document.getElementById("cli-baja-nombre");
        const bajaLoadingEl = document.getElementById("cli-baja-loading");
        const bajaPermitidaEl = document.getElementById("cli-baja-permitida");
        const bajaBloqueadaEl = document.getElementById("cli-baja-bloqueada");
        const bajaBloqListaEl = document.getElementById("cli-baja-turnos-lista");
        const bajaErrorEl = document.getElementById("cli-baja-error");
        const bajaIdInput = document.getElementById("cli-baja-id");
        const bajaReturnInput = document.getElementById("cli-baja-returnurl");
        const bajaSubmitBtn = document.getElementById("cli-baja-confirm-btn");

        document.addEventListener("click", async (ev) => {
            const btn = ev.target.closest(".cli-btn-baja");
            if (!btn) return;

            const id = btn.getAttribute("data-id");
            const nombre = btn.getAttribute("data-nombre") || `Cliente #${id}`;
            const returnUrl = btn.getAttribute("data-return-url") || "";

            if (bajaNombreEl) bajaNombreEl.textContent = nombre;
            if (bajaIdInput) bajaIdInput.value = id;
            if (bajaReturnInput) bajaReturnInput.value = returnUrl;

            bajaLoadingEl?.classList.remove("d-none");
            bajaPermitidaEl?.classList.add("d-none");
            bajaBloqueadaEl?.classList.add("d-none");
            bajaErrorEl?.classList.add("d-none");
            if (bajaSubmitBtn) bajaSubmitBtn.classList.add("d-none");

            const modal = bootstrap.Modal.getOrCreateInstance(modalBajaEl);
            modal.show();

            try {
                const resp = await fetch(`/Clientes/ResumenBaja/${encodeURIComponent(id)}`, {
                    headers: { "Accept": "application/json" }
                });
                bajaLoadingEl?.classList.add("d-none");

                if (!resp.ok) {
                    if (bajaErrorEl) {
                        bajaErrorEl.textContent = "No se pudo verificar el estado de los turnos del cliente.";
                        bajaErrorEl.classList.remove("d-none");
                    }
                    return;
                }

                const data = await resp.json();
                const bloqueantes = Array.isArray(data.turnosPendientesBloqueantes) ? data.turnosPendientesBloqueantes : [];

                if (!data.puedeDarseDeBaja && bloqueantes.length > 0) {
                    if (bajaBloqListaEl) {
                        bajaBloqListaEl.innerHTML = bloqueantes.map(t => {
                            const vencBadge = t.estaVencidoSinResolver
                                ? `<span class="cli-badge cli-badge-danger ms-1">Vencido sin resolver</span>`
                                : "";
                            const servTxt = t.resumenServicios ? escapeHtml(t.resumenServicios) : "Sin detalle de servicio";
                            return `
                                <div class="cli-blocking-row">
                                    <div>
                                        <div class="fw-bold">
                                            Turno #${t.idTurno} · ${escapeHtml(t.fecha)} (${escapeHtml((t.horaInicio || "").substring(0, 5))} - ${escapeHtml((t.horaFin || "").substring(0, 5))})
                                            ${vencBadge}
                                        </div>
                                        <div class="text-muted small">Estado: <strong>${escapeHtml(t.estado)}</strong> · ${servTxt}</div>
                                    </div>
                                    <a href="/Turnos/Details/${t.idTurno}" class="cli-btn cli-btn-sm">
                                        <i class="bi bi-box-arrow-up-right"></i> Ver turno
                                    </a>
                                </div>`;
                        }).join("");
                    }
                    bajaBloqueadaEl?.classList.remove("d-none");
                    if (bajaSubmitBtn) bajaSubmitBtn.classList.add("d-none");
                } else if (!data.puedeDarseDeBaja) {
                    if (bajaErrorEl) {
                        bajaErrorEl.textContent = "El cliente ya se encuentra inactivo.";
                        bajaErrorEl.classList.remove("d-none");
                    }
                } else {
                    bajaPermitidaEl?.classList.remove("d-none");
                    if (bajaSubmitBtn) bajaSubmitBtn.classList.remove("d-none");
                }
            } catch {
                bajaLoadingEl?.classList.add("d-none");
                if (bajaErrorEl) {
                    bajaErrorEl.textContent = "Ocurrió un error al consultar los turnos pendientes del cliente.";
                    bajaErrorEl.classList.remove("d-none");
                }
            }
        });
    }

    // =========================================================================
    // 4. Modal Reactivar Cliente (Index y Details)
    // =========================================================================
    const modalReactivarEl = document.getElementById("modalReactivarCliente");
    if (modalReactivarEl) {
        const reactNombreEl = document.getElementById("cli-react-nombre");
        const reactNotaWebEl = document.getElementById("cli-react-nota-acceso");
        const reactIdInput = document.getElementById("cli-react-id");
        const reactReturnInput = document.getElementById("cli-react-returnurl");

        document.addEventListener("click", (ev) => {
            const btn = ev.target.closest(".cli-btn-reactivar");
            if (!btn) return;

            const id = btn.getAttribute("data-id");
            const nombre = btn.getAttribute("data-nombre") || `Cliente #${id}`;
            const tieneWeb = btn.getAttribute("data-tiene-web") === "true";
            const returnUrl = btn.getAttribute("data-return-url") || "";

            if (reactNombreEl) reactNombreEl.textContent = nombre;
            if (reactIdInput) reactIdInput.value = id;
            if (reactReturnInput) reactReturnInput.value = returnUrl;
            if (reactNotaWebEl) {
                reactNotaWebEl.textContent = tieneWeb
                    ? "Al reactivar este cliente con cuenta web se restaurará su estado Activo y volverá a estar disponible en Gestión de Turnos (se respetará cualquier bloqueo de seguridad independiente de Identity)."
                    : "Este es un cliente presencial sin credenciales web: volverá al estado Activo para atención en el salón y Turnos, manteniendo deshabilitado el acceso al portal web.";
            }

            const modal = bootstrap.Modal.getOrCreateInstance(modalReactivarEl);
            modal.show();
        });
    }
})();
