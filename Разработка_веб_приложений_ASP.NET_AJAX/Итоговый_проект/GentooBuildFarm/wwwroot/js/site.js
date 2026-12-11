async function postJson(url, body) {
    const token = document.querySelector('meta[name="csrf-token"]')?.content;
    const response = await fetch(url, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token ?? '' },
        body: JSON.stringify(body ?? {})
    });
    if (!response.ok) {
        const messages = { 400: 'Некорректный запрос', 401: 'Требуется вход', 403: 'Недостаточно прав' };
        throw new Error(messages[response.status] ?? `Ошибка ${response.status}`);
    }
    return response.status === 204 ? null : response.json();
}


// Preserve directory structure when a user selects a folder with webkitdirectory.
document.addEventListener('DOMContentLoaded', () => {
    const folderInput = document.querySelector('#package-folder');
    if (!folderInput) return;
    const form = folderInput.closest('form');
    const status = document.querySelector('#folder-selection-status');

    folderInput.addEventListener('change', () => {
        form.querySelectorAll('.folder-path-field').forEach(x => x.remove());
        const selected = Array.from(folderInput.files || []);
        for (const file of selected) {
            const hidden = document.createElement('input');
            hidden.type = 'hidden';
            hidden.name = 'FilePaths';
            hidden.value = file.webkitRelativePath || file.name;
            hidden.className = 'folder-path-field';
            form.appendChild(hidden);
        }
        if (status) {
            status.textContent = selected.length
                ? `Выбрано файлов: ${selected.length}. Структура каталогов будет сохранена.`
                : 'Выбери папку пакета и укажи категорию либо выбери папку категории.';
        }
    });
});
