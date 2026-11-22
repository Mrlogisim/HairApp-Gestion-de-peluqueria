// wwwroot/js/servicios.js - VERSIÓN CORREGIDA
class ServiciosManager {
    constructor() {
        console.log('✅ ServiciosManager inicializado');
        this.init();
    }

    init() {
        // Configurar todos los event listeners
        this.setupModalDetalles();
        this.setupModalEditar();
        this.setupModalEliminar();
        this.setupModalCrearInsumos();
        this.setupModalEditarInsumos();
        this.setupAutoCloseAlerts();
    }

    setupModalDetalles() {
        const modalDetalles = document.getElementById('modalDetalles');
        if (modalDetalles) {
            modalDetalles.addEventListener('show.bs.modal', (event) => {
                console.log('📝 Modal Detalles abierto');
                const button = event.relatedTarget;
                this.cargarModalDetalles(button);
            });
        } else {
            console.error('❌ modalDetalles no encontrado en el DOM');
        }
    }

    setupModalEditar() {
        const modalEditar = document.getElementById('modalEditar');
        if (modalEditar) {
            modalEditar.addEventListener('show.bs.modal', (event) => {
                console.log('✏️ Modal Editar abierto');
                const button = event.relatedTarget;
                this.cargarModalEditar(button);
            });
        } else {
            console.error('❌ modalEditar no encontrado en el DOM');
        }
    }

    setupModalEliminar() {
        const modalEliminar = document.getElementById('modalEliminar');
        if (modalEliminar) {
            modalEliminar.addEventListener('show.bs.modal', (event) => {
                console.log('🗑️ Modal Eliminar abierto');
                const button = event.relatedTarget;
                this.cargarModalEliminar(button);
            });
        } else {
            console.error('❌ modalEliminar no encontrado en el DOM');
        }
    }

    setupAutoCloseAlerts() {
        const alerts = document.querySelectorAll('.alert');
        console.log(`🔔 ${alerts.length} alertas encontradas para auto-cierre`);
        alerts.forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected) {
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
                console.log('🆕 Modal Crear - Cargando insumos...');
                this.cargarInsumosModalCrear();
            });
        }
    }

    setupModalEditarInsumos() {
        const modalEditar = document.getElementById('modalEditar');
        if (modalEditar) {
            // IMPORTANTE: Usar el mismo event listener que setupModalEditar
            // pero con una lógica diferente para cargar insumos
            modalEditar.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                this.cargarModalEditarCompleto(button);
            });
        }
    }

    cargarModalDetalles(button) {
        try {
            console.log('📋 Cargando datos en modal detalles:', button);

            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');
            const descripcion = button.getAttribute('data-descripcion') || 'Sin descripción disponible';
            const precio = button.getAttribute('data-precio');
            const duracion = button.getAttribute('data-duracion');

            console.log('Datos extraídos:', { id, nombre, precio, duracion });

            // Validar que los elementos existen antes de asignar
            this.setElementText('detalle-id', '#' + id);
            this.setElementText('detalle-nombre', nombre);
            this.setElementText('detalle-descripcion', descripcion);
            this.setElementText('detalle-precio', '$' + parseFloat(precio).toFixed(2));
            this.setElementText('detalle-duracion', duracion + ' minutos');

            this.configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion);

        } catch (error) {
            console.error('❌ Error en cargarModalDetalles:', error);
        }
    }

    setElementText(elementId, text) {
        const element = document.getElementById(elementId);
        if (element) {
            element.textContent = text;
        } else {
            console.error(`❌ Elemento #${elementId} no encontrado`);
        }
    }

    configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion) {
        const btnEditar = document.getElementById('btn-editar-desde-detalles');
        if (btnEditar) {
            btnEditar.onclick = () => {
                console.log('🔄 Cerrando detalles y abriendo edición...');

                // Cerrar modal de detalles
                const modalDetalles = bootstrap.Modal.getInstance(document.getElementById('modalDetalles'));
                if (modalDetalles) {
                    modalDetalles.hide();
                }

                // Llenar modal de editar
                this.setInputValue('edit-id', id);
                this.setInputValue('edit-nombre', nombre);
                this.setInputValue('edit-descripcion', descripcion !== 'Sin descripción disponible' ? descripcion : '');
                this.setInputValue('edit-precio', precio);
                this.setInputValue('edit-duracion', duracion);

                // Abrir modal de editar
                const modalEditar = new bootstrap.Modal(document.getElementById('modalEditar'));
                modalEditar.show();

                // Cargar insumos para este servicio
                this.cargarInsumosModalEditar(id);
            };
        } else {
            console.error('❌ Botón btn-editar-desde-detalles no encontrado');
        }
    }

    setInputValue(elementId, value) {
        const element = document.getElementById(elementId);
        if (element) {
            element.value = value;
        } else {
            console.error(`❌ Input #${elementId} no encontrado`);
        }
    }

    cargarModalEditar(button) {
        try {
            console.log('📝 Cargando datos básicos en modal editar');

            this.setInputValue('edit-id', button.getAttribute('data-id'));
            this.setInputValue('edit-nombre', button.getAttribute('data-nombre'));
            this.setInputValue('edit-descripcion', button.getAttribute('data-descripcion') || '');
            this.setInputValue('edit-precio', button.getAttribute('data-precio'));
            this.setInputValue('edit-duracion', button.getAttribute('data-duracion'));

        } catch (error) {
            console.error('❌ Error en cargarModalEditar:', error);
        }
    }

    cargarModalEditarCompleto(button) {
        console.log('🔄 Cargando modal editar completo');

        // Cargar datos básicos primero
        this.cargarModalEditar(button);

        // Luego cargar insumos
        const idServicio = button.getAttribute('data-id');
        console.log('ID Servicio para cargar insumos:', idServicio);
        this.cargarInsumosModalEditar(idServicio);
    }

    cargarModalEliminar(button) {
        try {
            console.log('🗑️ Cargando datos en modal eliminar');

            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');

            this.setInputValue('delete-id', id);
            this.setElementText('delete-nombre', nombre);

        } catch (error) {
            console.error('❌ Error en cargarModalEliminar:', error);
        }
    }

    async cargarInsumosModalCrear() {
        try {
            console.log('📦 Cargando insumos para modal crear...');
            const response = await fetch('/Servicios/ObtenerInsumosDisponibles');

            if (!response.ok) {
                throw new Error(`HTTP error! status: ${response.status}`);
            }

            const data = await response.json();
            console.log('Insumos recibidos para crear:', data);

            const contenedor = document.getElementById('lista-insumos-crear');
            if (contenedor) {
                contenedor.innerHTML = this.generarHTMLInsumos(data, []);
                console.log('✅ Insumos cargados en modal crear');
            }
        } catch (error) {
            console.error('❌ Error cargando insumos para crear:', error);
            const contenedor = document.getElementById('lista-insumos-crear');
            if (contenedor) {
                contenedor.innerHTML = '<p class="text-danger">Error cargando insumos: ' + error.message + '</p>';
            }
        }
    }

    async cargarInsumosModalEditar(idServicio) {
        try {
            console.log(`📦 Cargando insumos para editar servicio ID: ${idServicio}`);

            const [insumosResponse, asociadosResponse] = await Promise.all([
                fetch('/Servicios/ObtenerInsumosDisponibles'),
                fetch(`/Servicios/ObtenerInsumosDeServicio?id=${idServicio}`)
            ]);

            if (!insumosResponse.ok || !asociadosResponse.ok) {
                throw new Error('Error en una de las respuestas HTTP');
            }

            const insumos = await insumosResponse.json();
            const asociados = await asociadosResponse.json();

            console.log('Insumos disponibles:', insumos);
            console.log('Insumos asociados:', asociados);

            const contenedor = document.getElementById('lista-insumos-editar');
            if (contenedor) {
                contenedor.innerHTML = this.generarHTMLInsumos(insumos, asociados);
                console.log('✅ Insumos cargados en modal editar');
            }
        } catch (error) {
            console.error('❌ Error cargando insumos para editar:', error);
            const contenedor = document.getElementById('lista-insumos-editar');
            if (contenedor) {
                contenedor.innerHTML = '<p class="text-danger">Error cargando insumos: ' + error.message + '</p>';
            }
        }
    }

    generarHTMLInsumos(insumos, insumosAsociados) {
        if (!insumos || insumos.length === 0) {
            return '<p class="text-muted">No hay insumos disponibles</p>';
        }

        return insumos.map(insumo => {
            const checked = insumosAsociados.includes(insumo.id) ? "checked" : "";
            return `
                <div class="form-check">
                    <input class="form-check-input" type="checkbox"
                           name="insumosSeleccionados" value="${insumo.id}" 
                           id="edit-insumo-${insumo.id}" ${checked}>
                    <label class="form-check-label" for="edit-insumo-${insumo.id}">
                        ${insumo.nombre}
                    </label>
                </div>`;
        }).join('');
    }
}

// Inicialización única y segura
console.log('🚀 Inicializando ServiciosManager...');
document.addEventListener('DOMContentLoaded', function () {
    console.log('✅ DOM completamente cargado - creando ServiciosManager');
    window.serviciosManager = new ServiciosManager();
});