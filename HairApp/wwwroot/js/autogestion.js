(function () {
    "use strict";

    // Sidebar toggle en mobile
    const sidebar = document.getElementById("cliSidebar");
    const backdrop = document.getElementById("cliBackdrop");
    const btnOpen = document.getElementById("cliSidebarOpen");
    const btnClose = document.getElementById("cliSidebarClose");

    function toggleSidebar(open) {
        if (!sidebar || !backdrop) return;
        sidebar.classList.toggle("is-open", open);
        backdrop.classList.toggle("is-open", open);
    }

    btnOpen?.addEventListener("click", () => toggleSidebar(true));
    btnClose?.addEventListener("click", () => toggleSidebar(false));
    backdrop?.addEventListener("click", () => toggleSidebar(false));

    // ==============================================================
    // Motor interactivo de reserva y reprogramación (UC-15 / UC-16)
    // ==============================================================
    const bookingRoot = document.getElementById("cliBookingRoot");
    if (bookingRoot) {
        const prefix = bookingRoot.dataset.prefix || "InputCrear";
        const urlCatalogo = bookingRoot.dataset.urlCatalogo || "";
        const urlHorarios = bookingRoot.dataset.urlHorarios || "";
        const urlSimular = bookingRoot.dataset.urlSimular || "";
        const idTurnoExcluir = parseInt(bookingRoot.dataset.turnoExcluir || "0", 10) || null;

        const formEl = bookingRoot.closest("form");
        const tokenInput = formEl?.querySelector('input[name="__RequestVerificationToken"]');
        const fechaInput = document.getElementById("cliFechaTurno");
        const horaInput = document.getElementById("cliHoraTurno");
        const promoSelect = document.getElementById("cliPromoSelect");
        const asignacionesHost = document.getElementById("cliAsignacionesHidden");
        const serviciosContainer = document.getElementById("cliServiciosCatalogo");
        const slotsContainer = document.getElementById("cliHorariosContainer");
        const resumenHost = document.getElementById("cliResumenSimulacion");
        const alertsHost = document.getElementById("cliAlertasSimulacion");
        const btnSubmit = document.getElementById("cliBtnConfirmarTurno");

        const seleccionados = new Map();

        // Inicializar asignaciones precargadas
        document.querySelectorAll("[data-init-asig-servicio]").forEach((el) => {
            const idSrv = parseInt(el.dataset.initAsigServicio || "0", 10);
            const idPel = parseInt(el.dataset.initAsigPeluquero || "0", 10);
            if (idSrv > 0) {
                seleccionados.set(idSrv, idPel);
            }
        });

        function headersPostJson() {
            const h = { "Content-Type": "application/json" };
            if (tokenInput?.value) {
                h["RequestVerificationToken"] = tokenInput.value;
            }
            return h;
        }

        function getAsignacionesArray() {
            const arr = [];
            seleccionados.forEach((idPeluquero, idServicio) => {
                arr.push({ idServicio, idPeluquero });
            });
            return arr;
        }

        function syncHiddenInputs() {
            if (!asignacionesHost) return;
            asignacionesHost.innerHTML = "";
            let idx = 0;
            seleccionados.forEach((idPeluquero, idServicio) => {
                const i1 = document.createElement("input");
                i1.type = "hidden";
                i1.name = `${prefix}.Asignaciones[${idx}].IdServicio`;
                i1.value = String(idServicio);

                const i2 = document.createElement("input");
                i2.type = "hidden";
                i2.name = `${prefix}.Asignaciones[${idx}].IdPeluquero`;
                i2.value = String(idPeluquero);

                asignacionesHost.appendChild(i1);
                asignacionesHost.appendChild(i2);
                idx++;
            });
        }

        function formatMoney(v) {
            const n = Number(v || 0);
            return "$" + n.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
        }

        function renderServicios(catalogo) {
            if (!serviciosContainer || !catalogo?.servicios) return;
            serviciosContainer.innerHTML = "";

            catalogo.servicios.forEach((srv) => {
                const isSelected = seleccionados.has(srv.idServicio);
                const selectedPel = seleccionados.get(srv.idServicio) || 0;
                const noDisponible = srv.estadoDisponibilidad === "NoDisponible";

                const col = document.createElement("div");
                col.className = "col-md-6";

                const card = document.createElement("div");
                card.className = `cli-srv-card h-100 ${isSelected ? "is-selected" : ""} ${noDisponible && !isSelected ? "is-unavailable" : ""}`;

                const header = document.createElement("div");
                header.className = "d-flex justify-content-between align-items-start gap-2";

                const checkWrap = document.createElement("label");
                checkWrap.className = "d-flex align-items-start gap-2 mb-0 flex-grow-1 cursor-pointer";

                const chk = document.createElement("input");
                chk.type = "checkbox";
                chk.className = "form-check-input mt-1";
                chk.checked = isSelected;
                chk.disabled = noDisponible && !isSelected;

                const titleBox = document.createElement("div");
                const title = document.createElement("div");
                title.className = "fw-bold";
                title.textContent = srv.nombre;
                const meta = document.createElement("div");
                meta.className = "small text-muted";
                meta.textContent = `${srv.duracion} min · ${formatMoney(srv.precio)}`;
                titleBox.appendChild(title);
                titleBox.appendChild(meta);

                checkWrap.appendChild(chk);
                checkWrap.appendChild(titleBox);
                header.appendChild(checkWrap);

                const badge = document.createElement("span");
                badge.className = noDisponible
                    ? "badge text-bg-danger-subtle text-danger"
                    : "badge text-bg-primary-subtle text-primary";
                badge.textContent = srv.etiquetaDisponibilidad || "Disponible";
                header.appendChild(badge);
                card.appendChild(header);

                if (srv.descripcion) {
                    const desc = document.createElement("p");
                    desc.className = "small text-muted mt-2 mb-2";
                    desc.textContent = srv.descripcion;
                    card.appendChild(desc);
                }

                if (noDisponible && srv.mensajeIndisponibilidad) {
                    const warn = document.createElement("div");
                    warn.className = "small text-danger mt-1";
                    warn.textContent = srv.mensajeIndisponibilidad;
                    card.appendChild(warn);
                }

                const pelWrap = document.createElement("div");
                pelWrap.className = "mt-2";
                const pelLabel = document.createElement("label");
                pelLabel.className = "form-label small fw-semibold mb-1";
                pelLabel.textContent = "Profesional";
                const select = document.createElement("select");
                select.className = "form-select form-select-sm";
                select.disabled = !isSelected;

                const optEmpty = document.createElement("option");
                optEmpty.value = "0";
                optEmpty.textContent = "Seleccioná un profesional...";
                select.appendChild(optEmpty);

                (srv.peluqueros || []).forEach((p) => {
                    const opt = document.createElement("option");
                    opt.value = String(p.idPeluquero);
                    opt.textContent = p.disponibleEnHorario
                        ? p.nombreCompleto
                        : `${p.nombreCompleto} (no disponible en horario)`;
                    if (p.idPeluquero === selectedPel) {
                        opt.selected = true;
                    }
                    select.appendChild(opt);
                });

                chk.addEventListener("change", () => {
                    if (chk.checked) {
                        const firstAvail = (srv.peluqueros || []).find((p) => p.disponibleEnHorario)
                            || (srv.peluqueros || [])[0];
                        seleccionados.set(srv.idServicio, firstAvail ? firstAvail.idPeluquero : 0);
                    } else {
                        seleccionados.delete(srv.idServicio);
                    }
                    refreshAll();
                });

                select.addEventListener("change", () => {
                    if (seleccionados.has(srv.idServicio)) {
                        seleccionados.set(srv.idServicio, parseInt(select.value || "0", 10));
                        refreshAll();
                    }
                });

                pelWrap.appendChild(pelLabel);
                pelWrap.appendChild(select);
                card.appendChild(pelWrap);

                col.appendChild(card);
                serviciosContainer.appendChild(col);
            });
        }

        function renderSlots(slots) {
            if (!slotsContainer) return;
            slotsContainer.innerHTML = "";
            const asig = getAsignacionesArray();

            if (asig.length === 0 || asig.some((a) => !a.idPeluquero || a.idPeluquero <= 0)) {
                slotsContainer.innerHTML = '<div class="text-muted small">Seleccioná al menos un servicio y su profesional para consultar los horarios disponibles.</div>';
                return;
            }

            if (!slots || slots.length === 0) {
                slotsContainer.innerHTML = '<div class="alert alert-warning py-2 px-3 small mb-0">No hay horarios disponibles para la combinación y fecha seleccionadas.</div>';
                return;
            }

            const currentHora = (horaInput?.value || "").slice(0, 5);
            const grid = document.createElement("div");
            grid.className = "cli-slot-grid";

            slots.forEach((s) => {
                const hi = String(s.horaInicio || "").slice(0, 5);
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = `cli-slot-btn ${currentHora === hi ? "is-selected" : ""}`;
                btn.textContent = s.etiqueta || hi;
                btn.addEventListener("click", () => {
                    if (horaInput) {
                        horaInput.value = hi;
                    }
                    refreshSimulation();
                });
                grid.appendChild(btn);
            });

            slotsContainer.appendChild(grid);
        }

        function updatePromosDropdown(sim) {
            if (!promoSelect || !sim?.evaluacionPromociones) return;
            const currentVal = promoSelect.value;
            promoSelect.innerHTML = "";
            const optNone = document.createElement("option");
            optNone.value = "";
            optNone.textContent = "Sin promoción aplicada";
            promoSelect.appendChild(optNone);

            (sim.evaluacionPromociones.promocionesAplicables || []).forEach((p) => {
                const opt = document.createElement("option");
                opt.value = String(p.idPromocion);
                opt.textContent = `${p.nombrePromocion} (-${formatMoney(p.importeDescuento)})`;
                if (String(p.idPromocion) === currentVal) {
                    opt.selected = true;
                }
                promoSelect.appendChild(opt);
            });
        }

        function renderSimulacion(sim) {
            if (!resumenHost || !alertsHost) return;
            alertsHost.innerHTML = "";

            if (!sim) {
                resumenHost.innerHTML = '<div class="text-muted small">Elegí fecha, servicios y profesional para ver el cálculo estimado.</div>';
                if (btnSubmit) btnSubmit.disabled = false;
                return;
            }

            const msgs = []
                .concat(sim.mensajesDisponibilidad || [])
                .concat(sim.conflictosEquipamiento || [])
                .concat(sim.conflictosInsumos || []);

            if (msgs.length > 0) {
                const ul = document.createElement("ul");
                ul.className = "mb-0 ps-3";
                msgs.forEach((m) => {
                    const li = document.createElement("li");
                    li.textContent = m;
                    ul.appendChild(li);
                });
                const box = document.createElement("div");
                box.className = "alert alert-danger small py-2";
                box.appendChild(ul);
                alertsHost.appendChild(box);
            }

            resumenHost.innerHTML = `
                <div class="d-flex justify-content-between small mb-1">
                    <span class="text-muted">Duración total estimada</span>
                    <strong>${sim.duracionTotalMinutos || 0} min</strong>
                </div>
                <div class="d-flex justify-content-between small mb-1">
                    <span class="text-muted">Horario estimado</span>
                    <strong>${sim.horaInicioEvaluada ? String(sim.horaInicioEvaluada).slice(0, 5) : "--:--"} - ${sim.horaFinEfectiva ? String(sim.horaFinEfectiva).slice(0, 5) : "--:--"}</strong>
                </div>
                <div class="d-flex justify-content-between small mb-1">
                    <span class="text-muted">Subtotal servicios</span>
                    <span>${formatMoney(sim.subtotal)}</span>
                </div>
                <div class="d-flex justify-content-between small mb-2">
                    <span class="text-muted">Descuento promoción</span>
                    <span class="text-success fw-semibold">-${formatMoney(sim.descuento)}</span>
                </div>
                <div class="d-flex justify-content-between align-items-center pt-2 border-top">
                    <span class="fw-bold">Total estimado</span>
                    <span class="fs-5 fw-bold text-primary">${formatMoney(sim.totalEstimado)}</span>
                </div>
            `;

            if (btnSubmit) {
                const ready = Boolean(sim.valido);
                btnSubmit.disabled = !ready;
            }
        }

        async function refreshCatalogAndSlots() {
            syncHiddenInputs();
            const fecha = fechaInput?.value || null;
            const horaInicio = horaInput?.value ? horaInput.value : null;
            const asignaciones = getAsignacionesArray();

            const [catRes, slotsRes] = await Promise.all([
                fetch(urlCatalogo, {
                    method: "POST",
                    headers: headersPostJson(),
                    body: JSON.stringify({
                        fecha,
                        horaInicio,
                        idTurnoExcluir,
                        asignacionesSeleccionadas: asignaciones
                    })
                }),
                fecha && asignaciones.length > 0 && asignaciones.every((a) => a.idPeluquero > 0)
                    ? fetch(urlHorarios, {
                        method: "POST",
                        headers: headersPostJson(),
                        body: JSON.stringify({
                            fecha,
                            idTurnoExcluir,
                            asignaciones
                        })
                    })
                    : Promise.resolve(null)
            ]);

            if (catRes.ok) {
                const cat = await catRes.json();
                renderServicios(cat);
            }

            if (slotsRes && slotsRes.ok) {
                const slots = await slotsRes.json();
                renderSlots(slots);
            } else {
                renderSlots([]);
            }
        }

        async function refreshSimulation() {
            syncHiddenInputs();
            const fecha = fechaInput?.value || null;
            const horaInicio = horaInput?.value ? horaInput.value : null;
            const asignaciones = getAsignacionesArray();
            const idPromocionSeleccionada = promoSelect?.value ? parseInt(promoSelect.value, 10) : null;

            if (!fecha || asignaciones.length === 0) {
                renderSimulacion(null);
                return;
            }

            const res = await fetch(urlSimular, {
                method: "POST",
                headers: headersPostJson(),
                body: JSON.stringify({
                    fecha,
                    horaInicio,
                    idTurnoExcluir,
                    idPromocionSeleccionada,
                    asignaciones
                })
            });

            if (res.ok) {
                const sim = await res.json();
                updatePromosDropdown(sim);
                renderSimulacion(sim);
            }
        }

        async function refreshAll() {
            await refreshCatalogAndSlots();
            await refreshSimulation();
        }

        fechaInput?.addEventListener("change", refreshAll);
        horaInput?.addEventListener("change", refreshAll);
        promoSelect?.addEventListener("change", refreshSimulation);

        refreshAll();
    }

    // ==============================================================
    // Selector de estrellas en Mis Reseñas (UC-20)
    // ==============================================================
    const starHost = document.getElementById("cliStarPicker");
    const starInput = document.getElementById("cliCalificacionInput");
    if (starHost && starInput) {
        const btns = starHost.querySelectorAll("[data-star-val]");
        function paintStars(val) {
            btns.forEach((b) => {
                const v = parseInt(b.dataset.starVal || "0", 10);
                b.classList.toggle("is-on", v <= val);
            });
        }
        btns.forEach((b) => {
            b.addEventListener("click", () => {
                const val = parseInt(b.dataset.starVal || "5", 10);
                starInput.value = String(val);
                paintStars(val);
            });
        });
        paintStars(parseInt(starInput.value || "5", 10));
    }

    // ==============================================================
    // Calendario mensual del cliente (UC-17)
    // ==============================================================
    const calRoot = document.getElementById("cliCalendarioRoot");
    if (calRoot) {
        const gridEl = document.getElementById("cliCalendarioGrid");
        const labelEl = document.getElementById("cliCalendarioMesLabel");
        const urlEventos = calRoot.dataset.urlEventos || "";
        let anio = parseInt(calRoot.dataset.anio || "2026", 10);
        let mes = parseInt(calRoot.dataset.mes || "1", 10);

        const nombresMes = [
            "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
            "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"
        ];
        const nombresDias = ["Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom"];

        function renderCalendar(eventos) {
            if (!gridEl || !labelEl) return;
            labelEl.textContent = `${nombresMes[mes - 1]} ${anio}`;
            gridEl.innerHTML = "";

            nombresDias.forEach((d) => {
                const hd = document.createElement("div");
                hd.className = "cli-cal-head";
                hd.textContent = d;
                gridEl.appendChild(hd);
            });

            const firstDay = new Date(anio, mes - 1, 1);
            const offset = (firstDay.getDay() + 6) % 7;
            const daysInMonth = new Date(anio, mes, 0).getDate();
            const now = new Date();

            for (let i = 0; i < offset; i++) {
                const empty = document.createElement("div");
                empty.className = "cli-cal-cell is-empty";
                gridEl.appendChild(empty);
            }

            const eventosPorFecha = new Map();
            (eventos || []).forEach((ev) => {
                if (!eventosPorFecha.has(ev.fechaIso)) {
                    eventosPorFecha.set(ev.fechaIso, []);
                }
                eventosPorFecha.get(ev.fechaIso).push(ev);
            });

            for (let d = 1; d <= daysInMonth; d++) {
                const iso = `${anio}-${String(mes).padStart(2, "0")}-${String(d).padStart(2, "0")}`;
                const cell = document.createElement("div");
                const isToday = now.getFullYear() === anio && (now.getMonth() + 1) === mes && now.getDate() === d;
                cell.className = `cli-cal-cell ${isToday ? "is-today" : ""}`;

                const dayLabel = document.createElement("div");
                dayLabel.className = "cli-cal-day";
                dayLabel.textContent = String(d);
                cell.appendChild(dayLabel);

                (eventosPorFecha.get(iso) || []).forEach((ev) => {
                    const link = document.createElement("a");
                    link.href = ev.urlDetalle || "#";
                    const st = String(ev.estado || "").toLowerCase();
                    const cls = st === "cancelado" ? "ev-cancelado" : (st.includes("concluido") ? "ev-finalizado" : "");
                    link.className = `cli-cal-event ${cls}`;
                    link.title = `${ev.horaInicio} - ${ev.horaFin}: ${ev.serviciosResumen} (${ev.estado})`;
                    link.textContent = `${ev.horaInicio} ${ev.serviciosResumen}`;
                    cell.appendChild(link);
                });

                gridEl.appendChild(cell);
            }
        }

        async function loadMonth() {
            const res = await fetch(`${urlEventos}?anio=${anio}&mes=${mes}`);
            if (res.ok) {
                const data = await res.json();
                renderCalendar(data);
            }
        }

        document.getElementById("cliCalPrev")?.addEventListener("click", () => {
            mes--;
            if (mes < 1) { mes = 12; anio--; }
            loadMonth();
        });
        document.getElementById("cliCalNext")?.addEventListener("click", () => {
            mes++;
            if (mes > 12) { mes = 1; anio++; }
            loadMonth();
        });
        document.getElementById("cliCalHoy")?.addEventListener("click", () => {
            const h = new Date();
            anio = h.getFullYear();
            mes = h.getMonth() + 1;
            loadMonth();
        });

        loadMonth();
    }
})();
