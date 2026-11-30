// wwwroot/js/servicios.js
class ServiciosManager {
    constructor() {
        this.init();
    }

    init() {
        this.setupModalDetalles();
        this.setupModalEditar();
        this.setupModalEliminar();
        this.setupModalCrearInsumos();
        this.setupAutoCloseAlerts();
    }

    escapeHtml(value) {
        if (value === null || value === undefined) return '';
        return String(value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    setupModalDetalles() {
        const modalDetalles = document.getElementById('modalDetalles');
        if (modalDetalles) {
            modalDetalles.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                if (!button) return;
                this.cargarModalDetalles(button);
            });
        }
    }

    setupModalEditar() {
        const modalEditar = document.getElementById('modalEditar');
        if (modalEditar) {
            modalEditar.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                if (!button) return;
                this.cargarModalEditarCompleto(button);
            });
        }
    }

    setupModalEliminar() {
        const modalEliminar = document.getElementById('modalEliminar');
        if (modalEliminar) {
            modalEliminar.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                if (!button) return;
                this.cargarModalEliminar(button);
            });
        }
    }

    setupAutoCloseAlerts() {
        const alerts = document.querySelectorAll('.alert');
        alerts.forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    const bsAlert = new bootstrap.Alert(alert);
                    bsAlert.close();
                }
            }, 5000);
        });
    }

    setupModalCrearInsumos() {
        const modalCrear = document.getElementById('modalCrear');
        if (modalCrear) {
            modalCrear.addEventListener('show.bs.modal', () => {
                this.cargarInsumosModalCrear();
                this.cargarEquipamientosModalCrear();
            });
        }
    }

    cargarModalDetalles(button) {
        try {
            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');
            const descripcion = button.getAttribute('data-descripcion') || 'Sin descripción disponible';
            const precio = button.getAttribute('data-precio');
            const duracion = button.getAttribute('data-duracion');
            const estado = button.getAttribute('data-estado') || 'Activo';

            this.setElementText('detalle-id', '#' + id);
            this.setElementText('detalle-nombre', nombre);
            this.setElementText('detalle-descripcion', descripcion);
            const precioNum = Number.parseFloat(String(precio || '0').replace(',', '.'));
            this.setElementText('detalle-precio', '$' + (Number.isFinite(precioNum) ? precioNum.toFixed(2) : '0.00'));
            this.setElementText('detalle-duracion', duracion + ' minutos');

            const estadoEl = document.getElementById('detalle-estado');
            if (estadoEl) {
                estadoEl.textContent = estado;
                estadoEl.className = estado === 'Activo' ? 'badge bg-success' : 'badge bg-secondary';
            }

            this.cargarAsociacionesModalDetalles(id);
            this.configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion);
        } catch (error) {
            console.error('Error en cargarModalDetalles:', error);
        }
    }

    setElementText(elementId, text) {
        const element = document.getElementById(elementId);
        if (element) {
            element.textContent = text;
        }
    }

    configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion) {
        const btnEditar = document.getElementById('btn-editar-desde-detalles');
        if (btnEditar) {
            btnEditar.onclick = () => {
                const modalDetalles = bootstrap.Modal.getInstance(document.getElementById('modalDetalles'));
                if (modalDetalles) {
                    modalDetalles.hide();
                }

                this.setInputValue('edit-id', id);
                this.setInputValue('edit-nombre', nombre);
                this.setInputValue('edit-descripcion', descripcion !== 'Sin descripción disponible' ? descripcion : '');
                this.setInputValue('edit-precio', precio);
                this.setInputValue('edit-duracion', duracion);

                const modalEditar = bootstrap.Modal.getOrCreateInstance(document.getElementById('modalEditar'));
                modalEditar.show();

                this.cargarInsumosModalEditar(id);
                this.cargarEquipamientosModalEditar(id);
            };
        }
    }

    setInputValue(elementId, value) {
        const element = document.getElementById(elementId);
        if (element) {
            element.value = value;
        }
    }

    cargarModalEditar(button) {
        try {
            this.setInputValue('edit-id', button.getAttribute('data-id'));
            this.setInputValue('edit-nombre', button.getAttribute('data-nombre'));
            this.setInputValue('edit-descripcion', button.getAttribute('data-descripcion') || '');
            this.setInputValue('edit-precio', button.getAttribute('data-precio'));
            this.setInputValue('edit-duracion', button.getAttribute('data-duracion'));
        } catch (error) {
            console.error('Error en cargarModalEditar:', error);
        }
    }

    cargarModalEditarCompleto(button) {
        this.cargarModalEditar(button);
        const idServicio = button.getAttribute('data-id');
        this.cargarInsumosModalEditar(idServicio);
        this.cargarEquipamientosModalEditar(idServicio);
    }

    cargarModalEliminar(button) {
        try {
            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');

            this.setInputValue('delete-id', id);
            this.setElementText('delete-nombre', nombre);
        } catch (error) {
            console.error('Error en cargarModalEliminar:', error);
        }
    }

    async cargarInsumosModalCrear() {
        const contenedor = document.getElementById('lista-insumos-crear');
        if (!contenedor) return;
        try {
            const response = await fetch('/Servicios/ObtenerInsumosDisponibles');
            if (!response.ok) throw new Error(`HTTP error! status: ${response.status}`);
            const data = await response.json();
            contenedor.innerHTML = this.generarHTMLInsumos(data, new Map(), 'crear');
            this.vincularEventosInsumos(contenedor);
        } catch (error) {
            contenedor.innerHTML = '<p class="text-danger mb-0">Error cargando insumos.</p>';
        }
    }

    async cargarInsumosModalEditar(idServicio) {
        const contenedor = document.getElementById('lista-insumos-editar');
        if (!contenedor) return;
        try {
            const [insumosResponse, asociadosResponse] = await Promise.all([
                fetch('/Servicios/ObtenerInsumosDisponibles'),
                fetch(`/Servicios/ObtenerInsumosDetalleDeServicio?id=${idServicio}`)
            ]);
            if (!insumosResponse.ok || !asociadosResponse.ok) throw new Error('Error HTTP');
            const insumos = await insumosResponse.json();
            const asociados = await asociadosResponse.json();
            const mapaAsociados = new Map(asociados.map(a => [a.idTipoInsumo, a.cantidadEstimada]));
            contenedor.innerHTML = this.generarHTMLInsumos(insumos, mapaAsociados, 'edit');
            this.vincularEventosInsumos(contenedor);
        } catch (error) {
            contenedor.innerHTML = '<p class="text-danger mb-0">Error cargando insumos.</p>';
        }
    }

    generarHTMLInsumos(insumos, mapaAsociados, prefix) {
        if (!insumos || insumos.length === 0) {
            return '<p class="text-muted mb-0">No hay insumos disponibles</p>';
        }

        const esMap = mapaAsociados instanceof Map;
        return insumos.map(insumo => {
            const estaAsociado = esMap ? mapaAsociados.has(insumo.id) : false;
            const cantPrev = esMap && estaAsociado ? Number(mapaAsociados.get(insumo.id)) : 0;
            const valorInput = cantPrev > 0 ? cantPrev : 1;
            const disabledAttr = estaAsociado ? '' : 'disabled';
            const inputId = `${prefix}-insumo-${insumo.id}`;
            const unidad = insumo.unidadMedida ? this.escapeHtml(insumo.unidadMedida) : 'u.';

            return `
                <div class="d-flex justify-content-between align-items-center gap-2 border-bottom py-1 ins-srv-row">
                    <div class="form-check mb-0">
                        <input class="form-check-input ins-srv-check" type="checkbox" id="${inputId}" ${estaAsociado ? 'checked' : ''}>
                        <label class="form-check-label" for="${inputId}">
                            <strong>${this.escapeHtml(insumo.nombre)}</strong>
                            <small class="text-muted d-block">Unidad: ${unidad}</small>
                        </label>
                    </div>
                    <div class="d-flex align-items-center gap-1">
                        <label class="small text-muted mb-0" for="${inputId}-qty">Cant. est. (${unidad})</label>
                        <input type="hidden" name="insumosConCantidad.Index" value="${insumo.id}" class="ins-srv-input" ${disabledAttr} />
                        <input type="hidden" name="insumosConCantidad[${insumo.id}].IdTipoInsumo" value="${insumo.id}" class="ins-srv-input" ${disabledAttr} />
                        <input type="number" id="${inputId}-qty"
                               name="insumosConCantidad[${insumo.id}].CantidadEstimada"
                               value="${valorInput}" min="0.001" step="0.001"
                               class="form-control form-control-sm ins-srv-input"
                               style="width: 96px;" ${disabledAttr} required />
                    </div>
                </div>`;
        }).join('');
    }

    vincularEventosInsumos(contenedor) {
        contenedor.querySelectorAll('.ins-srv-check').forEach(chk => {
            chk.addEventListener('change', () => {
                const row = chk.closest('.ins-srv-row');
                if (!row) return;
                const enabled = chk.checked;
                row.querySelectorAll('.ins-srv-input').forEach(inp => {
                    inp.disabled = !enabled;
                });
            });
        });
    }

    async cargarEquipamientosModalCrear() {
        const contenedor = document.getElementById('lista-equipamientos-crear');
        if (!contenedor) return;
        try {
            const response = await fetch('/Servicios/ObtenerEquipamientosDisponibles');
            if (!response.ok) throw new Error('Error HTTP');
            const data = await response.json();
            contenedor.innerHTML = this.generarHTMLEquipamientos(data, new Map(), 'crear');
            this.vincularEventosEquipamientos(contenedor);
        } catch (error) {
            contenedor.innerHTML = '<p class="text-danger mb-0">Error cargando equipamientos.</p>';
        }
    }

    async cargarEquipamientosModalEditar(idServicio) {
        const contenedor = document.getElementById('lista-equipamientos-editar');
        if (!contenedor) return;
        try {
            const [dispResp, asocResp] = await Promise.all([
                fetch(`/Servicios/ObtenerEquipamientosDisponibles?servicioId=${idServicio}`),
                fetch(`/Servicios/ObtenerEquipamientosDeServicio?id=${idServicio}`)
            ]);
            if (!dispResp.ok || !asocResp.ok) throw new Error('Error HTTP');

            const disponibles = await dispResp.json();
            const asociados = await asocResp.json();
            const mapaAsociados = new Map(asociados.map(a => [a.idEquipamiento, a.cantidadRequerida]));

            contenedor.innerHTML = this.generarHTMLEquipamientos(disponibles, mapaAsociados, 'edit');
            this.vincularEventosEquipamientos(contenedor);
        } catch (error) {
            contenedor.innerHTML = '<p class="text-danger mb-0">Error cargando equipamientos.</p>';
        }
    }

    async cargarAsociacionesModalDetalles(idServicio) {
        const contInsumos = document.getElementById('detalle-insumos');
        const contEquips = document.getElementById('detalle-equipamientos');
        const contPromos = document.getElementById('detalle-promociones');

        if (contInsumos) contInsumos.innerHTML = '<span class="text-muted small">Cargando insumos asociados...</span>';
        if (contEquips) contEquips.innerHTML = '<span class="text-muted small">Cargando equipamientos asociados...</span>';
        if (contPromos) contPromos.innerHTML = '<span class="text-muted small">Cargando promociones asociadas...</span>';

        try {
            const resp = await fetch(`/Servicios/ObtenerDetalleAsociaciones?id=${idServicio}`);
            if (!resp.ok) throw new Error('Error HTTP');
            const data = await resp.json();

            if (contInsumos) {
                const insumos = data.insumos || [];
                if (insumos.length === 0) {
                    contInsumos.innerHTML = '<span class="text-muted small">Este servicio no posee tipos de insumo asociados.</span>';
                } else {
                    const html = insumos.map(i => {
                        const marca = i.marca ? ` <small class="text-muted">(${this.escapeHtml(i.marca)})</small>` : '';
                        const cant = Number(i.cantidadEstimada || 0);
                        const textoCant = cant > 0 ? `${cant} ${this.escapeHtml(i.unidadMedida || '')}`.trim() : this.escapeHtml(i.unidadMedida || 'Sin cantidad');
                        const unidad = textoCant ? `<span class="badge bg-secondary rounded-pill">${textoCant}</span>` : '';
                        return `<li class="list-group-item d-flex justify-content-between align-items-center py-1 px-2">
                                    <span>${this.escapeHtml(i.nombre)}${marca}</span>
                                    ${unidad}
                                </li>`;
                    }).join('');
                    contInsumos.innerHTML = `<ul class="list-group list-group-flush">${html}</ul>`;
                }
            }

            if (contEquips) {
                const equipamientos = data.equipamientos || [];
                if (equipamientos.length === 0) {
                    contEquips.innerHTML = '<span class="text-muted small">Este servicio no posee equipamientos asociados.</span>';
                } else {
                    const itemsHtml = equipamientos.map(item => {
                        const detalle = [];
                        if (item.marca) detalle.push(this.escapeHtml(item.marca));
                        if (item.nroSerie) detalle.push(`Serie: ${this.escapeHtml(item.nroSerie)}`);
                        const extra = detalle.length > 0 ? ` <small class="text-muted">(${detalle.join(' · ')})</small>` : '';
                        return `<li class="list-group-item d-flex justify-content-between align-items-center py-1 px-2">
                                    <span>${this.escapeHtml(item.nombre)}${extra}</span>
                                    <span class="badge bg-primary rounded-pill">Cant. requerida: ${item.cantidadRequerida}</span>
                                </li>`;
                    }).join('');
                    contEquips.innerHTML = `<ul class="list-group list-group-flush">${itemsHtml}</ul>`;
                }
            }

            if (contPromos) {
                const promociones = data.promociones || [];
                if (promociones.length === 0) {
                    contPromos.innerHTML = '<span class="text-muted small">Este servicio funciona de forma independiente (sin promociones asociadas).</span>';
                } else {
                    const promosHtml = promociones.map(p => {
                        const desc = p.tipoDescuento === 'Porcentual'
                            ? `${Number(p.valor).toFixed(2)}% OFF`
                            : `$${Number(p.valor).toFixed(2)} OFF`;
                        const badgeClass = p.estado === 'Activo' ? 'bg-success' : 'bg-secondary';
                        const comboTxt = p.cantidadServiciosCombo > 1 ? `Combo de ${p.cantidadServiciosCombo} servicios` : '1 servicio';
                        return `<li class="list-group-item d-flex justify-content-between align-items-center py-1 px-2">
                                    <div>
                                        <a href="/Promociones/Details/${p.idPromocion}" class="fw-semibold text-decoration-none">${this.escapeHtml(p.nombre)}</a>
                                        <small class="text-muted d-block">${this.escapeHtml(p.fechaInicio)} al ${this.escapeHtml(p.fechaFin)} · ${comboTxt}</small>
                                    </div>
                                    <div class="d-flex align-items-center gap-1">
                                        <span class="badge bg-info text-dark">${desc}</span>
                                        <span class="badge ${badgeClass}">${this.escapeHtml(p.estado)}</span>
                                    </div>
                                </li>`;
                    }).join('');
                    contPromos.innerHTML = `<ul class="list-group list-group-flush">${promosHtml}</ul>`;
                }
            }
        } catch (error) {
            if (contInsumos) contInsumos.innerHTML = '<span class="text-danger small">No se pudieron cargar los insumos.</span>';
            if (contEquips) contEquips.innerHTML = '<span class="text-danger small">No se pudieron cargar los equipamientos del servicio.</span>';
            if (contPromos) contPromos.innerHTML = '<span class="text-danger small">No se pudieron cargar las promociones asociadas.</span>';
        }
    }

    generarHTMLEquipamientos(equipamientos, mapaAsociados, prefix) {
        if (!equipamientos || equipamientos.length === 0) {
            return '<p class="text-muted small mb-0">No hay equipamientos activos registrados.</p>';
        }

        return equipamientos.map(eq => {
            const estaAsociado = mapaAsociados.has(eq.id);
            const cantidadReq = estaAsociado ? mapaAsociados.get(eq.id) : 1;
            const checkId = `${prefix}-eq-${eq.id}`;
            const disabledAttr = estaAsociado ? '' : 'disabled';

            const infoExtra = [];
            if (eq.marca) infoExtra.push(this.escapeHtml(eq.marca));
            if (eq.nroSerie) infoExtra.push(`Serie: ${this.escapeHtml(eq.nroSerie)}`);
            infoExtra.push(`Disp: ${eq.cantidad}`);
            if (eq.estado && eq.estado !== 'Activo') infoExtra.push(this.escapeHtml(eq.estado));

            return `
                <div class="d-flex justify-content-between align-items-center gap-2 border-bottom py-1 eq-srv-row">
                    <div class="form-check mb-0">
                        <input class="form-check-input eq-srv-check" type="checkbox" id="${checkId}" ${estaAsociado ? 'checked' : ''}>
                        <label class="form-check-label" for="${checkId}">
                            <strong>${this.escapeHtml(eq.nombre)}</strong>
                            <small class="text-muted d-block">${infoExtra.join(' · ')}</small>
                        </label>
                    </div>
                    <div class="d-flex align-items-center gap-1">
                        <label class="small text-muted mb-0" for="${checkId}-qty">Req.</label>
                        <input type="hidden" name="equipamientosSeleccionados.Index" value="${eq.id}" class="eq-srv-input" ${disabledAttr} />
                        <input type="hidden" name="equipamientosSeleccionados[${eq.id}].IdEquipamiento" value="${eq.id}" class="eq-srv-input" ${disabledAttr} />
                        <input type="number" id="${checkId}-qty"
                               name="equipamientosSeleccionados[${eq.id}].CantidadRequerida"
                               value="${cantidadReq}" min="1" step="1"
                               class="form-control form-control-sm eq-srv-input"
                               style="width: 78px;" ${disabledAttr} required />
                    </div>
                </div>`;
        }).join('');
    }

    vincularEventosEquipamientos(contenedor) {
        contenedor.querySelectorAll('.eq-srv-check').forEach(chk => {
            chk.addEventListener('change', () => {
                const row = chk.closest('.eq-srv-row');
                if (!row) return;
                const enabled = chk.checked;
                row.querySelectorAll('.eq-srv-input').forEach(inp => {
                    inp.disabled = !enabled;
                });
            });
        });
    }
}

document.addEventListener('DOMContentLoaded', function () {
    window.serviciosManager = new ServiciosManager();
});
