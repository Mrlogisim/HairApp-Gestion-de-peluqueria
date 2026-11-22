// wwwroot/js/peluqueros.js
class PeluquerosManager {
    constructor() {
        console.log('✅ PeluquerosManager inicializado');
        this.init();
    }

    init() {
        this.setupModalDetalles();
        this.setupModalEditar();
        this.setupModalEliminar();
        this.setupAutoCloseAlerts();
        this.setupValidaciones();
    }

    setupModalDetalles() {
        const modalDetalles = document.getElementById('modalDetalles');
        if (modalDetalles) {
            modalDetalles.addEventListener('show.bs.modal', (event) => {
                console.log('📝 Modal Detalles abierto');
                const button = event.relatedTarget;
                this.cargarModalDetalles(button);
            });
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
        }
    }

    setupAutoCloseAlerts() {
        const alerts = document.querySelectorAll('.alert');
        alerts.forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected) {
                    const bsAlert = new bootstrap.Alert(alert);
                    bsAlert.close();
                }
            }, 5000);
        });
    }

    setupValidaciones() {
        // Validación en tiempo real para teléfono (crear)
        const telefonoCrear = document.getElementById('telefonoCrear');
        if (telefonoCrear) {
            telefonoCrear.addEventListener('blur', () => {
                this.validarTelefonoUnico(telefonoCrear.value, 0, 'telefonoErrorCrear');
            });
        }

        // Validación en tiempo real para email (crear)
        const emailCrear = document.getElementById('emailCrear');
        if (emailCrear) {
            emailCrear.addEventListener('blur', () => {
                if (emailCrear.value) {
                    this.validarEmailUnico(emailCrear.value, 0, 'emailErrorCrear');
                }
            });
        }

        // Validación en tiempo real para teléfono (editar)
        const telefonoEditar = document.getElementById('edit-telefono');
        if (telefonoEditar) {
            telefonoEditar.addEventListener('blur', () => {
                const id = document.getElementById('edit-id').value;
                this.validarTelefonoUnico(telefonoEditar.value, id, 'telefonoErrorEditar');
            });
        }

        // Validación en tiempo real para email (editar)
        const emailEditar = document.getElementById('edit-email');
        if (emailEditar) {
            emailEditar.addEventListener('blur', () => {
                if (emailEditar.value) {
                    const id = document.getElementById('edit-id').value;
                    this.validarEmailUnico(emailEditar.value, id, 'emailErrorEditar');
                }
            });
        }
    }

    async validarTelefonoUnico(telefono, id, errorElementId) {
        if (!telefono) return;

        try {
            const response = await fetch(`/Peluqueros/VerificarTelefono?telefono=${encodeURIComponent(telefono)}&id=${id}`);
            const data = await response.json();

            const errorElement = document.getElementById(errorElementId);
            const input = document.querySelector(`[id="${errorElementId.replace('Error', '')}"]`);

            if (data.existe) {
                input.classList.add('is-invalid');
                errorElement.textContent = 'Ya existe un peluquero con este teléfono.';
            } else {
                input.classList.remove('is-invalid');
                errorElement.textContent = '';
            }
        } catch (error) {
            console.error('Error validando teléfono:', error);
        }
    }

    async validarEmailUnico(email, id, errorElementId) {
        if (!email) return;

        try {
            const response = await fetch(`/Peluqueros/VerificarEmail?email=${encodeURIComponent(email)}&id=${id}`);
            const data = await response.json();

            const errorElement = document.getElementById(errorElementId);
            const input = document.querySelector(`[id="${errorElementId.replace('Error', '')}"]`);

            if (data.existe) {
                input.classList.add('is-invalid');
                errorElement.textContent = 'Ya existe un peluquero con este email.';
            } else {
                input.classList.remove('is-invalid');
                errorElement.textContent = '';
            }
        } catch (error) {
            console.error('Error validando email:', error);
        }
    }

    cargarModalDetalles(button) {
        try {
            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');
            const apellido = button.getAttribute('data-apellido');
            const telefono = button.getAttribute('data-telefono');
            const email = button.getAttribute('data-email') || 'No especificado';
            const especialidad = button.getAttribute('data-especialidad') || 'Sin especialidad';
            const activo = button.getAttribute('data-activo') === 'True';

            this.setElementText('detalle-id', '#' + id);
            this.setElementText('detalle-nombre-completo', `${nombre} ${apellido}`);
            this.setElementText('detalle-telefono', telefono);
            this.setElementText('detalle-email', email);
            this.setElementText('detalle-especialidad', especialidad);

            const estadoElement = document.getElementById('detalle-estado');
            if (estadoElement) {
                estadoElement.innerHTML = activo
                    ? '<span class="badge bg-success">Activo</span>'
                    : '<span class="badge bg-danger">Inactivo</span>';
            }

            this.configurarBotonEditarDesdeDetalles(button);

        } catch (error) {
            console.error('❌ Error en cargarModalDetalles:', error);
        }
    }

    configurarBotonEditarDesdeDetalles(button) {
        const btnEditar = document.getElementById('btn-editar-desde-detalles');
        if (btnEditar) {
            btnEditar.onclick = () => {
                const modalDetalles = bootstrap.Modal.getInstance(document.getElementById('modalDetalles'));
                if (modalDetalles) {
                    modalDetalles.hide();
                }

                // Llenar modal de editar con los datos del botón
                this.cargarModalEditar(button);

                const modalEditar = new bootstrap.Modal(document.getElementById('modalEditar'));
                modalEditar.show();
            };
        }
    }

    cargarModalEditar(button) {
        try {
            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');
            const apellido = button.getAttribute('data-apellido');
            const telefono = button.getAttribute('data-telefono');
            const email = button.getAttribute('data-email') || '';
            const especialidad = button.getAttribute('data-especialidad') || '';
            const activo = button.getAttribute('data-activo') === 'True';

            this.setInputValue('edit-id', id);
            this.setInputValue('edit-nombre', nombre);
            this.setInputValue('edit-apellido', apellido);
            this.setInputValue('edit-telefono', telefono);
            this.setInputValue('edit-email', email);
            this.setInputValue('edit-especialidad', especialidad);

            const activoCheckbox = document.getElementById('edit-activo');
            if (activoCheckbox) {
                activoCheckbox.checked = activo;
            }

            // Limpiar errores de validación anteriores
            this.limpiarErroresValidacion();

        } catch (error) {
            console.error('❌ Error en cargarModalEditar:', error);
        }
    }

    cargarModalEliminar(button) {
        try {
            const id = button.getAttribute('data-id');
            const nombre = button.getAttribute('data-nombre');

            this.setInputValue('delete-id', id);
            this.setElementText('delete-nombre', nombre);

        } catch (error) {
            console.error('❌ Error en cargarModalEliminar:', error);
        }
    }

    setElementText(elementId, text) {
        const element = document.getElementById(elementId);
        if (element) {
            element.textContent = text;
        }
    }

    setInputValue(elementId, value) {
        const element = document.getElementById(elementId);
        if (element) {
            element.value = value;
        }
    }

    limpiarErroresValidacion() {
        const errores = document.querySelectorAll('.is-invalid');
        errores.forEach(element => {
            element.classList.remove('is-invalid');
        });

        const mensajesError = document.querySelectorAll('.invalid-feedback');
        mensajesError.forEach(element => {
            element.textContent = '';
        });
    }
}

// Inicialización
console.log('🚀 Inicializando PeluquerosManager...');
document.addEventListener('DOMContentLoaded', function () {
    console.log('✅ DOM completamente cargado - creando PeluquerosManager');
    window.peluquerosManager = new PeluquerosManager();
});