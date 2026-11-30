// wwwroot/js/turnos.js
(function () {
    'use strict';

    function escapeHtml(value) {
        if (value === null || value === undefined) return '';
        return String(value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function formatMoney(num) {
        const val = Number(num || 0);
        return '$' + val.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function setupAutoCloseAlerts() {
        document.querySelectorAll('.trn-page .alert').forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    const instance = bootstrap.Alert.getOrCreateInstance(alert);
                    instance.close();
                }
            }, 6000);
        });
    }

    function setupCancelModal() {
        const modal = document.getElementById('modalCancelarTurno');
        if (!modal) return;

        modal.addEventListener('show.bs.modal', (ev) => {
            const btn = ev.relatedTarget;
            if (!btn) return;
            const id = btn.getAttribute('data-turno-id') || '';
            const resumen = btn.getAttribute('data-turno-resumen') || ('Turno #' + id);
            const inputId = document.getElementById('cancelar-turno-id');
            const labelResumen = document.getElementById('cancelar-turno-resumen');
            if (inputId) inputId.value = id;
            if (labelResumen) labelResumen.textContent = resumen;
        });
    }

    // ------------------------------------------------------------------
    // Formulario de Reserva / Modificación de Turno (_TurnoForm.cshtml)
    // ------------------------------------------------------------------
    function setupTurnoForm() {
        const root = document.getElementById('trn-form-root');
        if (!root) return;

        const stateEl = document.getElementById('trn-form-initial-state');
        let initialState = { asignaciones: [], idTurnoExcluir: null, esEspontaneo: false, idPromocionSeleccionada: null };
        if (stateEl && stateEl.textContent) {
            try { initialState = JSON.parse(stateEl.textContent); } catch { }
        }

        const form = document.getElementById('trn-main-form');
        const idClienteHidden = document.getElementById('IdClienteExistente');
        const cliNombreInput = document.getElementById('ClienteNombre');
        const cliApellidoInput = document.getElementById('ClienteApellido');
        const cliTelefonoInput = document.getElementById('ClienteTelefono');
        const cliDniInput = document.getElementById('ClienteDni');
        const clienteSearchInput = document.getElementById('trn-cliente-search');
        const clienteResultsBox = document.getElementById('trn-cliente-resultados');
        const clienteSelectedBanner = document.getElementById('trn-cliente-seleccionado');
        const clienteSelectedTexto = document.getElementById('trn-cliente-sel-texto');
        const btnLimpiarCliente = document.getElementById('trn-btn-limpiar-cliente');

        const fechaInput = document.getElementById('Fecha');
        const horaInicioInput = document.getElementById('HoraInicio');
        const horaFinManualInput = document.getElementById('HoraFinManual');
        const confirmarDuracionBox = document.getElementById('trn-confirmar-duracion-box');
        const confirmarDuracionChk = document.getElementById('ConfirmarDuracionMenor');
        const promoSelect = document.getElementById('IdPromocionSeleccionada');
        const slotsContainer = document.getElementById('trn-slots-disponibles');
        const btnCargarSlots = document.getElementById('trn-btn-cargar-slots');
        const btnRevisarConfirmar = document.getElementById('trn-btn-revisar-confirmar');
        const modalConfirmarEl = document.getElementById('modalConfirmarTurno');

        const asignacionesMap = new Map();
        (initialState.asignaciones || []).forEach(a => {
            if (a.idServicio > 0 && a.idPeluquero > 0) {
                asignacionesMap.set(Number(a.idServicio), Number(a.idPeluquero));
            }
        });

        let ultimaSimulacion = null;
        let simTimer = null;
        let searchTimer = null;

        function getAntiForgeryToken() {
            const inp = form ? form.querySelector('input[name="__RequestVerificationToken"]') : null;
            return inp ? inp.value : '';
        }

        function getAsignacionesActuales() {
            const lista = [];
            document.querySelectorAll('.trn-srv-check:checked').forEach(chk => {
                const idSrv = Number(chk.getAttribute('data-servicio-id'));
                const sel = document.querySelector(`.trn-pel-select[data-servicio-id="${idSrv}"]`);
                const idPel = sel && sel.value ? Number(sel.value) : (asignacionesMap.get(idSrv) || 0);
                if (idSrv > 0) {
                    lista.push({ idServicio: idSrv, idPeluquero: idPel });
                }
            });
            return lista;
        }

        function sincronizarHiddenInputsAsignaciones() {
            const cont = document.getElementById('trn-asignaciones-hidden');
            if (!cont) return;
            const lista = getAsignacionesActuales();
            cont.innerHTML = lista.map((a, idx) => `
                <input type="hidden" name="Asignaciones[${idx}].IdServicio" value="${a.idServicio}" />
                <input type="hidden" name="Asignaciones[${idx}].IdPeluquero" value="${a.idPeluquero}" />
            `).join('');
        }

        function actualizarEstilosTarjetasServicios() {
            document.querySelectorAll('.trn-srv-item').forEach(card => {
                const chk = card.querySelector('.trn-srv-check');
                const selWrap = card.querySelector('.trn-pel-select-wrap');
                if (chk && chk.checked) {
                    card.classList.add('is-selected');
                    if (selWrap) selWrap.classList.remove('d-none');
                } else {
                    card.classList.remove('is-selected');
                    if (selWrap) selWrap.classList.add('d-none');
                }
            });
        }

        async function buscarClientesAsync(term) {
            if (!clienteResultsBox) return;
            try {
                const resp = await fetch(`/Turnos/BuscarClientes?term=${encodeURIComponent(term || '')}`);
                if (!resp.ok) return;
                const lista = await resp.json();
                if (!lista || lista.length === 0) {
                    clienteResultsBox.innerHTML = '<div class="small text-muted p-2 border rounded bg-light">Sin coincidencias. Podés completar los datos abajo para registrarlo sin cuenta web.</div>';
                    return;
                }

                clienteResultsBox.innerHTML = lista.map(c => {
                    const docInfo = [
                        c.dni ? `DNI ${escapeHtml(c.dni)}` : null,
                        c.telefono ? `Tel: ${escapeHtml(c.telefono)}` : null,
                        c.tieneCuentaWeb ? 'Con cuenta web' : 'Sin cuenta web'
                    ].filter(Boolean).join(' · ');

                    return `
                        <button type="button" class="list-group-item list-group-item-action py-2 px-3 trn-cliente-opt"
                                data-id="${c.idCliente}"
                                data-nombre="${escapeHtml(c.nombre)}"
                                data-apellido="${escapeHtml(c.apellido)}"
                                data-dni="${escapeHtml(c.dni || '')}"
                                data-tel="${escapeHtml(c.telefono || '')}">
                            <div class="d-flex justify-content-between align-items-center">
                                <strong>${escapeHtml(c.nombreCompleto)}</strong>
                                <span class="badge ${c.tieneCuentaWeb ? 'bg-primary' : 'bg-secondary'}">${c.tieneCuentaWeb ? 'Usuario web' : 'Presencial'}</span>
                            </div>
                            <small class="text-muted">${docInfo}</small>
                        </button>`;
                }).join('');

                clienteResultsBox.querySelectorAll('.trn-cliente-opt').forEach(btn => {
                    btn.addEventListener('click', () => {
                        const id = btn.getAttribute('data-id');
                        if (idClienteHidden) idClienteHidden.value = id;
                        if (cliNombreInput) cliNombreInput.value = btn.getAttribute('data-nombre') || '';
                        if (cliApellidoInput) cliApellidoInput.value = btn.getAttribute('data-apellido') || '';
                        if (cliDniInput) cliDniInput.value = btn.getAttribute('data-dni') || '';
                        if (cliTelefonoInput) cliTelefonoInput.value = btn.getAttribute('data-tel') || '';

                        if (clienteSelectedTexto) {
                            clienteSelectedTexto.textContent = `${cliNombreInput?.value || ''} ${cliApellidoInput?.value || ''} (Cliente #${id})`;
                        }
                        if (clienteSelectedBanner) clienteSelectedBanner.classList.remove('d-none');
                        clienteResultsBox.innerHTML = '';
                        programarSimulacion();
                    });
                });
            } catch {
            }
        }

        if (clienteSearchInput) {
            clienteSearchInput.addEventListener('input', () => {
                clearTimeout(searchTimer);
                searchTimer = setTimeout(() => buscarClientesAsync(clienteSearchInput.value), 250);
            });
        }

        if (btnLimpiarCliente) {
            btnLimpiarCliente.addEventListener('click', () => {
                if (idClienteHidden) idClienteHidden.value = '';
                if (clienteSelectedBanner) clienteSelectedBanner.classList.add('d-none');
                if (cliNombreInput) cliNombreInput.value = '';
                if (cliApellidoInput) cliApellidoInput.value = '';
                if (cliDniInput) cliDniInput.value = '';
                if (cliTelefonoInput) cliTelefonoInput.value = '';
                programarSimulacion();
            });
        }

        async function recargarPeluquerosPorServiciosAsync() {
            const lista = getAsignacionesActuales();
            const ids = lista.map(a => a.idServicio);
            if (ids.length === 0) return;

            const fecha = fechaInput ? fechaInput.value : '';
            const horaIni = horaInicioInput ? horaInicioInput.value : '';
            const horaFin = horaFinManualInput && horaFinManualInput.value ? horaFinManualInput.value : '';

            const params = new URLSearchParams();
            if (fecha) params.append('fecha', fecha);
            ids.forEach(id => params.append('serviciosIds', String(id)));
            if (horaIni) params.append('horaInicio', horaIni);
            if (horaFin) params.append('horaFin', horaFin);
            if (initialState.idTurnoExcluir) params.append('idTurnoExcluir', String(initialState.idTurnoExcluir));

            try {
                const resp = await fetch(`/Turnos/ObtenerPeluquerosServicios?${params.toString()}`);
                if (!resp.ok) return;
                const data = await resp.json();

                data.forEach(srvGroup => {
                    const sel = document.querySelector(`.trn-pel-select[data-servicio-id="${srvGroup.idServicio}"]`);
                    const hint = document.querySelector(`.trn-pel-hint[data-servicio-id="${srvGroup.idServicio}"]`);
                    if (!sel) return;

                    const valorPrevio = sel.value ? Number(sel.value) : (asignacionesMap.get(srvGroup.idServicio) || 0);
                    const pels = srvGroup.peluqueros || [];

                    if (pels.length === 0) {
                        sel.innerHTML = '<option value="">-- Sin peluqueros habilitados --</option>';
                        if (hint) hint.textContent = 'Ningún peluquero activo realiza este servicio.';
                    } else {
                        const opts = ['<option value="">-- Seleccionar peluquero --</option>'];
                        pels.forEach(p => {
                            const marcaDisp = p.disponibleEnHorario ? 'Disponible' : 'Ocupado / No laborable';
                            opts.push(`<option value="${p.idPeluquero}" data-motivo="${escapeHtml(p.motivoNoDisponible || '')}">${escapeHtml(p.nombreCompleto)} (${marcaDisp})</option>`);
                        });
                        sel.innerHTML = opts.join('');

                        const match = pels.find(p => p.idPeluquero === valorPrevio)
                            || (pels.length === 1 ? pels[0] : pels.find(p => p.disponibleEnHorario));

                        if (match) {
                            sel.value = String(match.idPeluquero);
                            asignacionesMap.set(srvGroup.idServicio, match.idPeluquero);
                            if (hint) hint.textContent = match.disponibleEnHorario ? '' : (match.motivoNoDisponible || '');
                        } else if (hint) {
                            hint.textContent = 'Elegí un peluquero disponible para ese horario.';
                        }
                    }
                });

                sincronizarHiddenInputsAsignaciones();
            } catch {
            }
        }

        async function cargarHorariosDisponiblesAsync() {
            if (!slotsContainer) return;
            const lista = getAsignacionesActuales().filter(a => a.idServicio > 0 && a.idPeluquero > 0);
            const fecha = fechaInput ? fechaInput.value : '';

            if (!fecha || lista.length === 0) {
                slotsContainer.innerHTML = '<span class="small text-muted">Seleccioná al menos un servicio, un peluquero y la fecha para ver horarios disponibles.</span>';
                return;
            }

            slotsContainer.innerHTML = '<span class="small text-muted">Calculando horarios disponibles...</span>';
            try {
                const params = new URLSearchParams({
                    fecha,
                    asignacionesJson: JSON.stringify(lista),
                    espontaneo: String(Boolean(initialState.esEspontaneo))
                });
                if (initialState.idTurnoExcluir) params.append('idTurnoExcluir', String(initialState.idTurnoExcluir));

                const resp = await fetch(`/Turnos/ObtenerHorariosDisponibles?${params.toString()}`);
                if (!resp.ok) throw new Error();
                const slots = await resp.json();

                if (!slots || slots.length === 0) {
                    slotsContainer.innerHTML = '<span class="small text-danger fw-semibold">No hay franjas disponibles que cubran la duración completa en la fecha elegida.</span>';
                    return;
                }

                const horaActualVal = horaInicioInput ? horaInicioInput.value : '';
                slotsContainer.innerHTML = slots.map(s => {
                    const active = s.horaInicio === horaActualVal ? 'is-active' : '';
                    return `<button type="button" class="trn-slot-btn ${active}" data-ini="${s.horaInicio}" data-fin="${s.horaFin}">${escapeHtml(s.etiqueta)}</button>`;
                }).join('');

                slotsContainer.querySelectorAll('.trn-slot-btn').forEach(btn => {
                    btn.addEventListener('click', () => {
                        if (horaInicioInput) horaInicioInput.value = btn.getAttribute('data-ini') || '';
                        if (horaFinManualInput) horaFinManualInput.value = '';
                        slotsContainer.querySelectorAll('.trn-slot-btn').forEach(b => b.classList.remove('is-active'));
                        btn.classList.add('is-active');
                        recargarPeluquerosPorServiciosAsync().then(() => ejecutarSimulacionAsync());
                    });
                });
            } catch {
                slotsContainer.innerHTML = '<span class="small text-danger">No se pudieron consultar los horarios disponibles.</span>';
            }
        }

        async function ejecutarSimulacionAsync() {
            sincronizarHiddenInputsAsignaciones();
            const lista = getAsignacionesActuales();
            const fecha = fechaInput ? fechaInput.value : '';
            const horaIni = horaInicioInput && horaInicioInput.value ? horaInicioInput.value : null;
            const horaFinMan = horaFinManualInput && horaFinManualInput.value ? horaFinManualInput.value : null;
            const idCli = idClienteHidden && idClienteHidden.value ? Number(idClienteHidden.value) : null;
            const idPromo = promoSelect && promoSelect.value ? Number(promoSelect.value) : null;

            const payload = {
                idTurnoExcluir: initialState.idTurnoExcluir,
                esAtencionEspontanea: Boolean(initialState.esEspontaneo),
                fecha: fecha || undefined,
                horaInicio: horaIni,
                horaFinManual: horaFinMan,
                idClienteExistente: idCli,
                idPromocionSeleccionada: idPromo,
                asignaciones: lista
            };

            try {
                const resp = await fetch('/Turnos/SimularReserva', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: JSON.stringify(payload)
                });
                if (!resp.ok) return;
                const sim = await resp.json();
                ultimaSimulacion = sim;
                renderizarSimulacion(sim, idPromo);
            } catch {
            }
        }

        function renderizarSimulacion(sim, promoActualId) {
            const durEl = document.getElementById('resumen-duracion');
            const finEl = document.getElementById('resumen-hora-fin');
            const subEl = document.getElementById('resumen-subtotal');
            const descEl = document.getElementById('resumen-descuento');
            const totEl = document.getElementById('resumen-total');
            const alertasBox = document.getElementById('resumen-alertas');
            const recursosBox = document.getElementById('resumen-recursos');

            if (durEl) durEl.textContent = `${sim.duracionTotalMinutos || 0} min`;
            if (finEl) finEl.textContent = sim.horaFinEfectiva || sim.horaFinCalculada || '-';
            if (subEl) subEl.textContent = formatMoney(sim.subtotal);
            if (descEl) descEl.textContent = `-${formatMoney(sim.descuento)}`;
            if (totEl) totEl.textContent = formatMoney(sim.totalEstimado);

            if (horaFinManualInput && sim.horaFinCalculada) {
                horaFinManualInput.placeholder = sim.horaFinCalculada;
            }

            if (confirmarDuracionBox) {
                if (sim.horaFinMenorQueDuracionCalculada) {
                    confirmarDuracionBox.classList.remove('d-none');
                } else {
                    confirmarDuracionBox.classList.add('d-none');
                    if (confirmarDuracionChk) confirmarDuracionChk.checked = false;
                }
            }

            // Actualizar select de promociones elegibles
            if (promoSelect && sim.evaluacionPromociones) {
                const aplicables = sim.evaluacionPromociones.promocionesAplicables || [];
                const seleccionado = promoActualId ? String(promoActualId) : '';
                const opts = ['<option value="">-- Sin promoción --</option>'];
                aplicables.forEach(p => {
                    const descText = p.tipoDescuento === 'Porcentual'
                        ? `${p.valorDescuento}% OFF (-${formatMoney(p.importeDescuento)})`
                        : `${formatMoney(p.valorDescuento)} OFF`;
                    opts.push(`<option value="${p.idPromocion}">${escapeHtml(p.nombrePromocion)} · ${descText}</option>`);
                });
                promoSelect.innerHTML = opts.join('');
                if (seleccionado && aplicables.some(p => String(p.idPromocion) === seleccionado)) {
                    promoSelect.value = seleccionado;
                }
            }

            if (alertasBox) {
                const msgs = []
                    .concat(sim.mensajesDisponibilidad || [])
                    .concat(sim.conflictosEquipamiento || []);
                if (msgs.length > 0) {
                    alertasBox.innerHTML = msgs.map(m => `<div class="trn-notice trn-notice-danger mb-2"><i class="bi bi-exclamation-octagon me-1"></i>${escapeHtml(m)}</div>`).join('');
                } else if (sim.valido) {
                    alertasBox.innerHTML = '<div class="alert alert-success py-2 px-3 small mb-2"><i class="bi bi-check-circle me-1"></i>Disponibilidad de peluqueros y equipamiento verificada para el horario elegido.</div>';
                } else {
                    alertasBox.innerHTML = '';
                }
            }

            if (recursosBox) {
                const htmlPartes = [];
                (sim.equipamientosRequeridos || []).forEach(eq => {
                    htmlPartes.push(`<div class="small text-muted"><i class="bi bi-tools me-1"></i>Equipo: <strong>${escapeHtml(eq.nombre)}</strong> (req. ${eq.cantidadRequerida} / disp. ${eq.cantidadTotalInventario})</div>`);
                });
                (sim.insumosRequeridos || []).forEach(ins => {
                    const msg = ins.sinRecetaDefinida
                        ? 'sin cantidad estimada'
                        : `${ins.cantidadRequerida} ${ins.unidadMedida} (stock: ${ins.stockDisponible})`;
                    htmlPartes.push(`<div class="small ${ins.stockSuficiente ? 'text-muted' : 'text-danger fw-semibold'}"><i class="bi bi-droplet me-1"></i>Insumo: <strong>${escapeHtml(ins.nombreTipoInsumo)}</strong> (${escapeHtml(msg)})</div>`);
                });
                recursosBox.innerHTML = htmlPartes.join('');
            }
        }

        function programarSimulacion() {
            clearTimeout(simTimer);
            simTimer = setTimeout(() => ejecutarSimulacionAsync(), 180);
        }

        document.querySelectorAll('.trn-srv-check').forEach(chk => {
            chk.addEventListener('change', () => {
                actualizarEstilosTarjetasServicios();
                recargarPeluquerosPorServiciosAsync().then(() => {
                    cargarHorariosDisponiblesAsync();
                    ejecutarSimulacionAsync();
                });
            });
        });

        document.querySelectorAll('.trn-pel-select').forEach(sel => {
            sel.addEventListener('change', () => {
                const idSrv = Number(sel.getAttribute('data-servicio-id'));
                asignacionesMap.set(idSrv, sel.value ? Number(sel.value) : 0);
                cargarHorariosDisponiblesAsync();
                ejecutarSimulacionAsync();
            });
        });

        [fechaInput, horaInicioInput, horaFinManualInput, promoSelect].forEach(el => {
            if (!el) return;
            el.addEventListener('change', () => {
                if (el === fechaInput || el === horaInicioInput || el === horaFinManualInput) {
                    recargarPeluquerosPorServiciosAsync().then(() => {
                        if (el === fechaInput) cargarHorariosDisponiblesAsync();
                        ejecutarSimulacionAsync();
                    });
                } else {
                    ejecutarSimulacionAsync();
                }
            });
        });

        if (btnCargarSlots) {
            btnCargarSlots.addEventListener('click', () => cargarHorariosDisponiblesAsync());
        }

        if (btnRevisarConfirmar && modalConfirmarEl && form) {
            btnRevisarConfirmar.addEventListener('click', () => {
                sincronizarHiddenInputsAsignaciones();
                const resumenBody = document.getElementById('modal-confirmar-resumen');
                if (resumenBody) {
                    const cliTxt = `${cliNombreInput?.value || ''} ${cliApellidoInput?.value || ''}`.trim() || 'Sin especificar';
                    const fechaTxt = fechaInput?.value || '-';
                    const iniTxt = horaInicioInput?.value || '-';
                    const finTxt = ultimaSimulacion?.horaFinEfectiva || horaFinManualInput?.value || '-';
                    const totalTxt = ultimaSimulacion ? formatMoney(ultimaSimulacion.totalEstimado) : formatMoney(0);
                    const serviciosTxt = getAsignacionesActuales().map(a => {
                        const chk = document.querySelector(`.trn-srv-check[data-servicio-id="${a.idServicio}"]`);
                        const sel = document.querySelector(`.trn-pel-select[data-servicio-id="${a.idServicio}"]`);
                        const nomSrv = chk?.getAttribute('data-servicio-nombre') || `Servicio #${a.idServicio}`;
                        const nomPel = sel && sel.selectedIndex >= 0 ? sel.options[sel.selectedIndex].text : `Peluquero #${a.idPeluquero}`;
                        return `<li><strong>${escapeHtml(nomSrv)}</strong> — ${escapeHtml(nomPel)}</li>`;
                    }).join('');

                    resumenBody.innerHTML = `
                        <p class="mb-2"><strong>Cliente:</strong> ${escapeHtml(cliTxt)}</p>
                        <p class="mb-2"><strong>Fecha y horario:</strong> ${escapeHtml(fechaTxt)} de ${escapeHtml(iniTxt)} a ${escapeHtml(finTxt)}</p>
                        <p class="mb-1"><strong>Servicios y peluqueros:</strong></p>
                        <ul class="mb-2">${serviciosTxt || '<li class="text-danger">Sin servicios asignados</li>'}</ul>
                        <p class="mb-0"><strong>Total estimado:</strong> <span class="fs-5 fw-bold text-primary">${totalTxt}</span></p>
                    `;
                }

                const bsModal = bootstrap.Modal.getOrCreateInstance(modalConfirmarEl);
                bsModal.show();
            });
        }

        actualizarEstilosTarjetasServicios();
        sincronizarHiddenInputsAsignaciones();
        recargarPeluquerosPorServiciosAsync().then(() => {
            cargarHorariosDisponiblesAsync();
            ejecutarSimulacionAsync();
        });
    }

    // ------------------------------------------------------------------
    // Registrar / Finalización de Turno (Registrar.cshtml)
    // ------------------------------------------------------------------
    function setupRegistrarPage() {
        const root = document.getElementById('trn-registrar-root');
        if (!root) return;

        const fechaPrev = root.getAttribute('data-fecha-prevista') || '';
        const horaPrev = root.getAttribute('data-hora-fin-prevista') || '';
        const fechaRealInp = document.getElementById('FechaFinReal');
        const horaRealInp = document.getElementById('HoraFinReal');
        const tardanzaBadge = document.getElementById('reg-estado-tardanza-preview');
        const promoSel = document.getElementById('IdPromocionAplicar');
        const subtotal = Number(root.getAttribute('data-subtotal') || 0);
        const senaInp = document.getElementById('Sena');
        const descEl = document.getElementById('reg-resumen-descuento');
        const totEl = document.getElementById('reg-resumen-total');
        const saldoEl = document.getElementById('reg-resumen-saldo');

        function actualizarTardanza() {
            if (!fechaPrev || !horaPrev || !fechaRealInp || !horaRealInp || !tardanzaBadge) return;
            const prev = new Date(`${fechaPrev}T${horaPrev}:00`);
            const real = new Date(`${fechaRealInp.value}T${horaRealInp.value}:00`);
            if (isNaN(prev.getTime()) || isNaN(real.getTime())) return;

            const diffMin = Math.round((real.getTime() - prev.getTime()) / 60000);
            if (diffMin > 5) {
                tardanzaBadge.className = 'trn-badge trn-badge-tardanza';
                tardanzaBadge.innerHTML = `<span class="trn-dot"></span>Concluido con tardanza (+${diffMin} min respecto de ${horaPrev})`;
            } else {
                tardanzaBadge.className = 'trn-badge trn-badge-concluido';
                tardanzaBadge.innerHTML = `<span class="trn-dot"></span>Concluido en término (tolerancia máx. 5 min)`;
            }
        }

        function actualizarTotales() {
            let descuento = 0;
            if (promoSel && promoSel.selectedIndex >= 0) {
                const opt = promoSel.options[promoSel.selectedIndex];
                descuento = Number(opt.getAttribute('data-descuento') || 0);
            }
            const total = Math.max(0, subtotal - descuento);
            const sena = senaInp ? Math.max(0, Number(senaInp.value || 0)) : 0;
            const saldo = Math.max(0, total - sena);

            if (descEl) descEl.textContent = `-${formatMoney(descuento)}`;
            if (totEl) totEl.textContent = formatMoney(total);
            if (saldoEl) saldoEl.textContent = formatMoney(saldo);
        }

        [fechaRealInp, horaRealInp].forEach(el => {
            if (el) el.addEventListener('change', actualizarTardanza);
        });
        if (promoSel) promoSel.addEventListener('change', actualizarTotales);
        if (senaInp) senaInp.addEventListener('input', actualizarTotales);

        actualizarTardanza();
        actualizarTotales();
    }

    document.addEventListener('DOMContentLoaded', function () {
        setupAutoCloseAlerts();
        setupCancelModal();
        setupTurnoForm();
        setupRegistrarPage();
    });
})();
