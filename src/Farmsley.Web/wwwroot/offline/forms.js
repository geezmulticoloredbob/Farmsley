import { addRecords } from './queue.js';

const TYPES = { Vaccination: 'Vaccination', Drench: 'Drench', Treatment: 'Treatment', VetVisit: 'Vet visit', Other: 'Other' };
const OFF_FARM = 'off';

export function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
}

export function localToday() {
    const now = new Date();
    const two = number => String(number).padStart(2, '0');
    return `${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())}`;
}

export const countAnimals = count => `${count} ${count === 1 ? 'animal' : 'animals'}`;

function input(name, attributes) {
    const node = element(attributes.rows ? 'textarea' : 'input');
    node.name = name;
    for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, value);
    return node;
}

function select(name, options) {
    const node = element('select');
    node.name = name;
    node.required = true;
    node.append(...options.map(([value, text]) => new Option(text, value)));
    return node;
}

function field(label, control) {
    const wrapper = element('label', label, 'field');
    wrapper.append(control);
    return wrapper;
}

const textOf = control => control.value.trim() || null;

function treatmentFields() {
    const type = select('type', Object.entries(TYPES));
    const product = input('product', { maxlength: 150, required: '', autocomplete: 'off' });
    const dose = input('dose', { maxlength: 100, placeholder: 'e.g. 5 mL', autocomplete: 'off' });
    const withholding = input('withholding', { type: 'number', min: 0, max: 3650, step: 1, value: 0, required: '', inputmode: 'numeric' });
    const givenBy = input('administeredBy', { maxlength: 100, autocomplete: 'off' });
    product.addEventListener('input', () => product.setCustomValidity(product.value && !product.value.trim() ? 'Type the product.' : ''));
    return {
        fields: [
            field('Type', type), field('Product / description', product), field('Dose', dose),
            field('Withholding (days)', withholding), field('Administered by', givenBy),
        ],
        title: () => `${TYPES[type.value]}: ${product.value.trim()}`,
        entry: () => ({
            type: type.value, product: product.value.trim(), dose: textOf(dose),
            withholdingDays: Number(withholding.value), administeredBy: textOf(givenBy),
        }),
        skips: () => false,
    };
}

function moveFields(paddocks) {
    const to = select('to', [['', 'Choose…'], ...paddocks.map(paddock => [paddock.id, paddock.name]), [OFF_FARM, 'Off farm']]);
    const toPaddockId = () => to.value === OFF_FARM ? null : Number(to.value);
    return {
        fields: [field('Move to', to)],
        title: () => to.value === OFF_FARM ? 'Move off farm' : `Move to ${to.selectedOptions[0].textContent}`,
        entry: () => ({ toPaddockId: toPaddockId() }),
        skips: animal => to.value !== '' && animal.paddockId === toPaddockId(),
    };
}

export function recordForm({ kind, animalId, getHerd, displayName, onSaved }) {
    const wholePaddock = animalId == null;
    const { paddocks, statuses } = getHerd();
    const onFarm = new Set(statuses.filter(status => status.onFarm).map(status => status.id));
    const inPaddock = id => getHerd().animals.filter(animal => animal.paddockId === id && onFarm.has(animal.statusId));

    const kindFields = kind === 'move' ? moveFields(paddocks) : treatmentFields();
    const from = wholePaddock ? select('paddock', [['', 'Choose…'], ...paddocks.map(paddock => [paddock.id, ''])]) : null;
    const date = input('date', { type: 'date', max: localToday(), value: localToday(), required: '' });
    const notes = input('notes', { rows: 2 });
    const button = element('button', 'Save', 'button');
    const problem = element('p', null, 'alert');
    problem.setAttribute('role', 'alert');
    problem.hidden = true;

    const targets = () => (wholePaddock
        ? (from.value ? inPaddock(Number(from.value)) : [])
        : getHerd().animals.filter(animal => animal.id === animalId))
        .filter(animal => !kindFields.skips(animal));

    function refresh() {
        if (!wholePaddock) return;
        for (const option of [...from.options].slice(1)) {
            const name = paddocks.find(paddock => paddock.id === Number(option.value)).name;
            option.textContent = `${name} (${inPaddock(Number(option.value)).length})`;
        }
        button.textContent = from.value ? `Save for ${countAnimals(targets().length)}` : 'Save';
    }

    const form = element('form');
    form.append(...[
        problem, from && field('Paddock', from), ...kindFields.fields, field('Date', date), field('Notes', notes), button,
    ].filter(Boolean));
    form.addEventListener('change', refresh);
    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (button.disabled) return;
        problem.hidden = true;
        const chosen = targets();
        const fail = message => {
            problem.textContent = message;
            problem.hidden = false;
            problem.scrollIntoView({ block: 'center' });
        };
        if (chosen.length === 0) {
            return fail(wholePaddock && inPaddock(Number(from.value)).length === 0
                ? 'There are no animals in that paddock.'
                : wholePaddock ? 'They’re already in that paddock.' : 'It’s already there.');
        }

        button.disabled = true;
        const about = wholePaddock
            ? `${paddocks.find(paddock => paddock.id === Number(from.value)).name}, ${countAnimals(chosen.length)}`
            : displayName(chosen[0]);
        try {
            await addRecords(kind, kindFields.title(), about, chosen.map(animal => ({
                animalName: displayName(animal), animalId: animal.id, date: date.value, notes: textOf(notes), ...kindFields.entry(),
            })));
        } catch {
            button.disabled = false;
            return fail('This phone couldn’t save it. It may be out of space. Write it down before leaving this page.');
        }
        onSaved(chosen.length);
    });
    refresh();
    return { form, refresh };
}
