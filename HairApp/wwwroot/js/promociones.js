// wwwroot/js/promociones.js
class PromocionesManager {
    constructor() {
        this.init();
    }

    init() {
        this.setupCalculoPreview();
        this.setupModalEditar();
        this.setupModalDesactivar();
        this.setupSimulador();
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

    setupAutoCloseAlerts() {
        document.querySelectorAll('.alert-dismissible').forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    bootstrap.Alert.getOrCreateInstance(alert).close();
                }
            }, 6000);
        });
    }

    setupCalculoPreview() {
        document.querySelectorAll('.promo-calc-trigger').forEach(el => {
            const eventName = el.type === 'checkbox' || el.tagName === 'SELECT' ? 'change' : 'input';
            el.addEventListener(eventName, () => {
                const prefix = el.getAttribute('data-prefix');
                if (prefix) this.recalcularPreview(prefix);
            });
        });

        this.recalcularPreview('crear');
    }

    recalcularPreview(prefix) {
        const tipoEl = document.getElementById(`${prefix}-tipo`);
        const valorEl = document.getElementById(`${prefix}-valor`);
        const baseEl = document.getElementById(`${prefix}-preview-base`);
        const descEl = document.getElementById(`${prefix}-preview-desc`);
        const finalEl = document.getElementById(`${prefix}-preview-final`);
        const errEl = document.getElementById(`${prefix}-preview-error`);

        if (!tipoEl || !valorEl || !baseEl || !descEl || !finalEl || !errEl) return;

        const checks = document.querySelectorAll(`.promo-srv-check[data-prefix="${prefix}"]:checked`);
        let base = 0;
        checks.forEach(chk => {
            const p = Number.parseFloat(chk.getAttribute('data-precio') || '0');
            if (Number.isFinite(p)) base += p;
        });

        const tipo = tipoEl.value;
        const valor = Number.parseFloat(String(valorEl.value || '0').replace(',', '.')) || 0;
        let descuento = 0;
        let errorMsg = '';

        if (checks.length > 0 && valor > 0) {
            if (tipo === 'Porcentual') {
                if (valor > 100) {
                    errorMsg = 'El descuento porcentual no puede superar el 100%.';
                } else {
                    descuento = Math.round(base * (valor / 100) * 100) / 100;
                }
            } else if (tipo === 'MontoFijo') {
                if (valor > base) {
                    errorMsg = 'El monto fijo supera el subtotal de los servicios seleccionados.';
                } else {
                    descuento = Math.round(valor * 100) / 100;
                }
            }
        }

        const totalFinal = Math.max(0, Math.round((base - descuento) * 100) / 100);
        baseEl.textContent = `$${base.toFixed(2)}`;
        descEl.textContent = `$${descuento.toFixed(2)}`;
        finalEl.textContent = `$${totalFinal.toFixed(2)}`;

        if (errorMsg) {
            errEl.textContent = errorMsg;
            errEl.classList.remove('d-none');
        } else {
            errEl.textContent = '';
            errEl.classList.add('d-none');
        }
    }

    setupModalEditar() {
        document.querySelectorAll('.btn-editar-promo').forEach(btn => {
            btn.addEventListener('click', async () => {
                const id = btn.getAttribute('data-id');
                if (!id) return;

                try {
                    const resp = await fetch(`/Promociones/DetalleJson/${id}`);
                    if (!resp.ok) throw new Error(`HTTP ${resp.status}`);
                    const data = await resp.json();

                    document.getElementById('editar-id').value = data.id;
                    document.getElementById('editar-nombre').value = data.nombre || '';
                    document.getElementById('editar-descripcion').value = data.descripcion || '';
                    document.getElementById('editar-tipo').value = data.tipoDescuento || 'Porcentual';
                    document.getElementById('editar-valor').value = data.valor;
                    document.getElementById('editar-inicio').value = data.fechaInicio;
                    document.getElementById('editar-fin').value = data.fechaFin;
                    document.getElementById('editar-estado').value = data.estado || 'Activo';

                    const seleccionados = new Set((data.serviciosIds || []).map(Number));
                    const bloqueadoHistorico = Boolean(data.tieneAsignacionesConTurnoOConsumidas);

                    document.getElementById('editar-aviso-historico').classList.toggle('d-none', !bloqueadoHistorico);
                    document.getElementById('editar-tipo').disabled = bloqueadoHistorico;
                    document.getElementById('editar-valor').readOnly = bloqueadoHistorico;

                    // Remover inputs dinámicos previos
                    document.querySelectorAll('.editar-hidden-fallback, .editar-srv-dinamico').forEach(e => e.remove());

                    const listaEditar = document.getElementById('editar-lista-servicios');
                    if (listaEditar && Array.isArray(data.servicios)) {
                        const existentesEnLista = new Set(
                            Array.from(document.querySelectorAll('.promo-srv-check[data-prefix="editar"]')).map(c => Number(c.value))
                        );

                        data.servicios.forEach(srv => {
                            const srvId = Number(srv.id);
                            if (!existentesEnLista.has(srvId)) {
                                const row = document.createElement('div');
                                row.className = 'form-check d-flex justify-content-between align-items-center border-bottom py-1 editar-srv-dinamico';
                                const precioNum = Number(srv.precio || 0);
                                row.innerHTML = `
                                    <div>
                                        <input class="form-check-input promo-srv-check promo-calc-trigger"
                                               type="checkbox"
                                               name="ServiciosIds"
                                               value="${srvId}"
                                               id="editar-srv-dyn-${srvId}"
                                               data-prefix="editar"
                                               data-precio="${precioNum.toFixed(2)}"
                                               checked />
                                        <label class="form-check-label" for="editar-srv-dyn-${srvId}">
                                            ${this.escapeHtml(srv.nombre)} <span class="badge bg-secondary ms-1">${this.escapeHtml(srv.estado || 'Inactivo')}</span>
                                        </label>
                                    </div>
                                    <span class="badge bg-success-subtle text-success">$${precioNum.toFixed(2)}</span>
                                `;
                                const chkDyn = row.querySelector('.promo-calc-trigger');
                                if (chkDyn) {
                                    chkDyn.addEventListener('change', () => this.recalcularPreview('editar'));
                                }
                                listaEditar.appendChild(row);
                            }
                        });
                    }

                    const formEditar = document.getElementById('formEditarPromo');
                    if (bloqueadoHistorico && formEditar) {
                        const hidTipo = document.createElement('input');
                        hidTipo.type = 'hidden';
                        hidTipo.name = 'TipoDescuento';
                        hidTipo.value = data.tipoDescuento;
                        hidTipo.className = 'editar-hidden-fallback';
                        formEditar.appendChild(hidTipo);
                    }

                    document.querySelectorAll('.promo-srv-check[data-prefix="editar"]').forEach(chk => {
                        const srvId = Number(chk.value);
                        chk.checked = seleccionados.has(srvId);
                        chk.disabled = bloqueadoHistorico;

                        if (bloqueadoHistorico && chk.checked && formEditar) {
                            const hidSrv = document.createElement('input');
                            hidSrv.type = 'hidden';
                            hidSrv.name = 'ServiciosIds';
                            hidSrv.value = String(srvId);
                            hidSrv.className = 'editar-hidden-fallback';
                            formEditar.appendChild(hidSrv);
                        }
                    });

                    this.recalcularPreview('editar');

                    const modal = bootstrap.Modal.getOrCreateInstance(document.getElementById('modalEditarPromo'));
                    modal.show();
                } catch (err) {
                    console.error('Error al cargar promoción:', err);
                    alert('No se pudo cargar la promoción para editar.');
                }
            });
        });
    }

    setupModalDesactivar() {
        const modal = document.getElementById('modalDesactivarPromo');
        if (!modal) return;
        modal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const idEl = document.getElementById('desactivar-promo-id');
            const nomEl = document.getElementById('desactivar-promo-nombre');
            if (idEl) idEl.value = btn.getAttribute('data-id') || '';
            if (nomEl) nomEl.textContent = btn.getAttribute('data-nombre') || '';
        });
    }

    setupSimulador() {
        const btn = document.getElementById('btn-ejecutar-simulacion');
        const cont = document.getElementById('sim-resultado');
        if (!btn || !cont) return;

        btn.addEventListener('click', async () => {
            const fecha = document.getElementById('sim-fecha')?.value;
            const promoRaw = document.getElementById('sim-promo-id')?.value;
            const serviciosIds = Array.from(document.querySelectorAll('.sim-srv-check:checked')).map(c => Number(c.value));

            if (!fecha || serviciosIds.length === 0) {
                cont.classList.remove('d-none');
                cont.innerHTML = '<div class="alert alert-warning mb-0">Seleccioná una fecha de prestación y al menos un servicio.</div>';
                return;
            }

            const token = document.querySelector('#modalSimular input[name="__RequestVerificationToken"]')?.value
                || document.querySelector('input[name="__RequestVerificationToken"]')?.value
                || '';

            cont.classList.remove('d-none');
            cont.innerHTML = '<div class="text-muted small">Evaluando promociones...</div>';

            try {
                const resp = await fetch('/Promociones/SimularAplicacion', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': token
                    },
                    body: JSON.stringify({
                        fechaPrestacion: fecha,
                        serviciosIds: serviciosIds,
                        idPromocion: promoRaw ? Number(promoRaw) : null
                    })
                });

                const data = await resp.json();
                if (!resp.ok) {
                    cont.innerHTML = `<div class="alert alert-danger mb-0">${this.escapeHtml(data.message || 'No se pudo evaluar.')}</div>`;
                    return;
                }

                const aplicables = data.promocionesAplicables || [];
                const noAplicables = data.promocionesNoAplicables || [];

                let html = `<div class="alert alert-secondary py-2 mb-2 small">
                    Fecha de prestación: <strong>${this.escapeHtml(data.fechaPrestacion)}</strong> ·
                    Subtotal solicitado: <strong>$${Number(data.subtotalSinDescuento || 0).toFixed(2)}</strong> ·
                    Máximo por operación: <strong>${data.maximoPromocionesPorTurno || 1} promoción</strong>
                </div>`;

                if (aplicables.length > 0) {
                    html += '<h6 class="text-success fw-bold mt-2">Promociones aplicables</h6><div class="list-group mb-2">';
                    aplicables.forEach(p => {
                        const excluidos = (p.serviciosExcluidos || []).map(s => this.escapeHtml(s.nombre)).join(', ');
                        html += `<div class="list-group-item border-success-subtle">
                            <div class="d-flex justify-content-between align-items-center">
                                <strong>${this.escapeHtml(p.nombrePromocion)}</strong>
                                <span class="badge bg-success">Descuento: -$${Number(p.importeDescuento).toFixed(2)}</span>
                            </div>
                            <div class="small text-muted mt-1">
                                Base promocionable: $${Number(p.basePromocionable).toFixed(2)} ·
                                Total final: <strong class="text-success">$${Number(p.importeFinal).toFixed(2)}</strong>
                                ${excluidos ? `<br/>Servicios sin descuento (fuera de promo): ${excluidos}` : ''}
                            </div>
                        </div>`;
                    });
                    html += '</div>';
                } else {
                    html += '<div class="alert alert-warning py-2 mb-2 small">Ninguna promoción aplica para la fecha y combinación seleccionada.</div>';
                }

                if (noAplicables.length > 0) {
                    html += '<h6 class="text-muted fw-bold mt-2">Promociones no aplicables</h6><div class="list-group">';
                    noAplicables.forEach(p => {
                        const motivos = (p.motivosRechazo || []).map(m => `<li>${this.escapeHtml(m)}</li>`).join('');
                        html += `<div class="list-group-item">
                            <div class="d-flex justify-content-between align-items-center">
                                <strong>${this.escapeHtml(p.nombrePromocion)}</strong>
                                <span class="badge bg-secondary">No aplica</span>
                            </div>
                            <ul class="small text-danger mb-0 mt-1 ps-3">${motivos}</ul>
                        </div>`;
                    });
                    html += '</div>';
                }

                cont.innerHTML = html;
            } catch (err) {
                console.error('Error al simular:', err);
                cont.innerHTML = '<div class="alert alert-danger mb-0">Error al ejecutar la simulación.</div>';
            }
        });
    }
}

document.addEventListener('DOMContentLoaded', () => {
    window.promocionesManager = new PromocionesManager();
});
