// wwwroot/js/servicios.js
class ServiciosManager {
    constructor() {
        this.initEventListeners();
        this.setupModalHandlers();
    }

    initEventListeners() {
        document.addEventListener('DOMContentLoaded', () => {
            this.setupModalDetalles();
            this.setupModalEditar();
            this.setupModalEliminar();
            this.setupAutoCloseAlerts();
            this.setupModalCrearInsumos();
            this.setupModalEditarInsumos();
        });
    }

    setupModalDetalles() {
        const modalDetalles = document.getElementById('modalDetalles');
        if (modalDetalles) {
            modalDetalles.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                this.cargarModalDetalles(button);
            });
        }
    }

    setupModalEditar() {
        const modalEditar = document.getElementById('modalEditar');
        if (modalEditar) {
            modalEditar.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                this.cargarModalEditar(button);
            });
        }
    }

    setupModalEliminar() {
        const modalEliminar = document.getElementById('modalEliminar');
        if (modalEliminar) {
            modalEliminar.addEventListener('show.bs.modal', (event) => {
                const button = event.relatedTarget;
                this.cargarModalEliminar(button);
            });
        }
    }

    setupAutoCloseAlerts() {
        const alerts = document.querySelectorAll('.alert');
        alerts.forEach(alert => {
            setTimeout(() => {
                const bsAlert = new bootstrap.Alert(alert);
                bsAlert.close();
            }, 5000);
        });
    }

    setupModalCrearInsumos() {
        document.getElementById('modalCrear')?.addEventListener('show.bs.modal', () => {
            this.cargarInsumosModalCrear();
        });
    }

    setupModalEditarInsumos() {
        document.getElementById('modalEditar')?.addEventListener('show.bs.modal', (event) => {
            const button = event.relatedTarget;
            this.cargarModalEditarCompleto(button);
        });
    }

    cargarModalDetalles(button) {
        const id = button.getAttribute('data-id');
        const nombre = button.getAttribute('data-nombre');
        const descripcion = button.getAttribute('data-descripcion') || 'Sin descripción disponible';
        const precio = button.getAttribute('data-precio');
        const duracion = button.getAttribute('data-duracion');

        document.getElementById('detalle-id').textContent = '#' + id;
        document.getElementById('detalle-nombre').textContent = nombre;
        document.getElementById('detalle-descripcion').textContent = descripcion;
        document.getElementById('detalle-precio').textContent = '$' + parseFloat(precio).toFixed(2);
        document.getElementById('detalle-duracion').textContent = duracion + ' minutos';

        this.configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion);
    }

    configurarBotonEditarDesdeDetalles(id, nombre, descripcion, precio, duracion) {
        document.getElementById('btn-editar-desde-detalles').onclick = () => {
            const modalDetalles = bootstrap.Modal.getInstance(document.getElementById('modalDetalles'));
            modalDetalles.hide();

            document.getElementById('edit-id').value = id;
            document.getElementById('edit-nombre').value = nombre;
            document.getElementById('edit-descripcion').value = descripcion !== 'Sin descripción disponible' ? descripcion : '';
            document.getElementById('edit-precio').value = precio;
            document.getElementById('edit-duracion').value = duracion;

            const modalEditar = new bootstrap.Modal(document.getElementById('modalEditar'));
            modalEditar.show();
        };
    }

    cargarModalEditar(button) {
        document.getElementById('edit-id').value = button.getAttribute('data-id');
        document.getElementById('edit-nombre').value = button.getAttribute('data-nombre');
        document.getElementById('edit-descripcion').value = button.getAttribute('data-descripcion') || '';
        document.getElementById('edit-precio').value = button.getAttribute('data-precio');
        document.getElementById('edit-duracion').value = button.getAttribute('data-duracion');
    }

    cargarModalEditarCompleto(button) {
        // Cargar datos básicos primero
        this.cargarModalEditar(button);

        // Luego cargar insumos
        const idServicio = document.getElementById('edit-id').value;
        this.cargarInsumosModalEditar(idServicio);
    }

    cargarModalEliminar(button) {
        document.getElementById('delete-id').value = button.getAttribute('data-id');
        document.getElementById('delete-nombre').textContent = button.getAttribute('data-nombre');
    }

    async cargarInsumosModalCrear() {
        try {
            const response = await fetch('/Servicios/ObtenerInsumosDisponibles');
            const data = await response.json();
            const contenedor = document.getElementById('lista-insumos-crear');

            contenedor.innerHTML = this.generarHTMLInsumos(data, []);
        } catch (error) {
            console.error('Error cargando insumos:', error);
            document.getElementById('lista-insumos-crear').innerHTML =
                '<p class="text-danger">Error cargando insumos</p>';
        }
    }

    async cargarInsumosModalEditar(idServicio) {
        try {
            const [insumosResponse, asociadosResponse] = await Promise.all([
                fetch('/Servicios/ObtenerInsumosDisponibles'),
                fetch(`/Servicios/ObtenerInsumosDeServicio?id=${idServicio}`)
            ]);

            const insumos = await insumosResponse.json();
            const asociados = await asociadosResponse.json();
            const contenedor = document.getElementById('lista-insumos-editar');

            contenedor.innerHTML = this.generarHTMLInsumos(insumos, asociados);
        } catch (error) {
            console.error('Error cargando insumos para editar:', error);
            document.getElementById('lista-insumos-editar').innerHTML =
                '<p class="text-danger">Error cargando insumos</p>';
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
                           id="insumo-${insumo.id}" ${checked}>
                    <label class="form-check-label" for="insumo-${insumo.id}">
                        ${insumo.nombre}
                    </label>
                </div>`;
        }).join('');
    }
}

// Inicializar cuando el DOM esté listo
document.addEventListener('DOMContentLoaded', function () {
    new ServiciosManager();
});