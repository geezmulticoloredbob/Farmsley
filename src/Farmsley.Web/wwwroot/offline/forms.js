import { addRecords, editGroup } from './queue.js';

const TYPES = { Vaccination: 'Vaccination', Drench: 'Drench', Treatment: 'Treatment', VetVisit: 'Vet visit', Other: 'Other' };
const CLASSES = ['Cow', 'Heifer', 'Bull', 'Steer', 'Calf'];
const CALF_TYPES = ['Heifer', 'Bull', 'Steer'];
export const ORIGINS = { Purchased: 'Purchased', OwnerBred: 'Owner Bred' };
const OFF_FARM = 'off';
const NONE = 'none';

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

function needsText(control, message) {
    control.addEventListener('input', () => control.setCustomValidity(control.value && !control.value.trim() ? message : ''));
}

function choose(control, value) {
    if ([...control.options].some(option => option.value === String(value))) {
        control.value = value;
        return;
    }
    if (control.options[0]?.value !== '') control.prepend(new Option('Choose again…', ''));
    control.value = '';
}

const optionalId = control => control.value === NONE ? null : Number(control.value);
const itemOptions = items => items.map(item => [item.id, item.name]);

function buildForm(fields, save) {
    const button = element('button', 'Save', 'button');
    const problem = element('p', null, 'alert');
    problem.setAttribute('role', 'alert');
    problem.hidden = true;

    const form = element('form');
    form.append(problem, ...fields.filter(Boolean), button);
    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (button.disabled) return;
        problem.hidden = true;
        button.disabled = true;
        const failure = await save().catch(() =>
            'This phone couldn’t save it. It may be out of space. Write it down before leaving this page.');
        if (!failure) return;
        button.disabled = false;
        problem.textContent = failure;
        problem.hidden = false;
        problem.scrollIntoView({ block: 'center' });
    });
    return { form, button };
}

async function saveEdit(groupId, details, changes) {
    const outcome = await editGroup(groupId, details, changes);
    return {
        saved: null,
        synced: 'This synced while you were editing, so your changes weren’t saved. Make them in the full app.',
        unsure: 'The last sync was cut off, so Farmsley may already have this. Try again once it has synced.',
    }[outcome];
}

function treatmentFields(entry) {
    const type = select('type', Object.entries(TYPES));
    const product = input('product', { maxlength: 150, required: '', autocomplete: 'off' });
    const dose = input('dose', { maxlength: 100, placeholder: 'e.g. 5 mL', autocomplete: 'off' });
    const withholding = input('withholding', { type: 'number', min: 0, max: 3650, step: 1, value: 0, required: '', inputmode: 'numeric' });
    const givenBy = input('administeredBy', { maxlength: 100, autocomplete: 'off' });
    needsText(product, 'Type the product.');
    if (entry) {
        choose(type, entry.type);
        product.value = entry.product;
        dose.value = entry.dose ?? '';
        withholding.value = entry.withholdingDays;
        givenBy.value = entry.administeredBy ?? '';
    }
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

function moveFields(paddocks, entry) {
    const to = select('to', [['', 'Choose…'], ...itemOptions(paddocks), [OFF_FARM, 'Off farm']]);
    const toPaddockId = () => to.value === OFF_FARM ? null : Number(to.value);
    if (entry) choose(to, entry.toPaddockId ?? OFF_FARM);
    return {
        fields: [field('Move to', to)],
        title: () => to.value === OFF_FARM ? 'Move off farm' : `Move to ${to.selectedOptions[0].textContent}`,
        entry: () => ({ toPaddockId: toPaddockId() }),
        skips: animal => to.value !== '' && animal.paddockId === toPaddockId(),
    };
}

function commonFields(entry) {
    const date = input('date', { type: 'date', max: localToday(), value: entry?.date ?? localToday(), required: '' });
    const notes = input('notes', { rows: 2 });
    notes.value = entry?.notes ?? '';
    return {
        fields: [field('Date', date), field('Notes', notes)],
        entry: () => ({ date: date.value, notes: textOf(notes) }),
    };
}

export function recordForm({ kind, animalId, getHerd, displayName, onSaved }) {
    const wholePaddock = animalId == null;
    const { paddocks, statuses } = getHerd();
    const onFarm = new Set(statuses.filter(status => status.onFarm).map(status => status.id));
    const inPaddock = id => getHerd().animals.filter(animal => animal.paddockId === id && onFarm.has(animal.statusId));

    const kindFields = kind === 'move' ? moveFields(paddocks) : treatmentFields();
    const common = commonFields();
    const from = wholePaddock ? select('paddock', [['', 'Choose…'], ...paddocks.map(paddock => [paddock.id, ''])]) : null;

    const targets = () => (wholePaddock
        ? (from.value ? inPaddock(Number(from.value)) : [])
        : getHerd().animals.filter(animal => animal.id === animalId || (animal.offlineId && animal.offlineId === animalId)))
        .filter(animal => !kindFields.skips(animal));

    const { form, button } = buildForm([from && field('Paddock', from), ...kindFields.fields, ...common.fields], async () => {
        const chosen = targets();
        if (chosen.length === 0) {
            return wholePaddock && inPaddock(Number(from.value)).length === 0
                ? 'There are no animals in that paddock.'
                : wholePaddock ? 'They’re already in that paddock.' : 'It’s already there.';
        }
        const about = wholePaddock
            ? `${paddocks.find(paddock => paddock.id === Number(from.value)).name}, ${countAnimals(chosen.length)}`
            : displayName(chosen[0]);
        await addRecords(kind, kindFields.title(), about, chosen.map(animal => ({
            animalName: displayName(animal),
            ...(typeof animal.id === 'number' ? { animalId: animal.id } : { animalOfflineId: animal.offlineId }),
            ...common.entry(),
            ...kindFields.entry(),
        })));
        onSaved(chosen.length);
    });

    function refresh() {
        if (!wholePaddock) return;
        for (const option of [...from.options].slice(1)) {
            const name = paddocks.find(paddock => paddock.id === Number(option.value)).name;
            option.textContent = `${name} (${inPaddock(Number(option.value)).length})`;
        }
        button.textContent = from.value ? `Save for ${countAnimals(targets().length)}` : 'Save';
    }
    form.addEventListener('change', refresh);
    refresh();
    return { form, refresh };
}

export function editRecordForm({ record, getHerd, onSaved }) {
    const { kind, groupId, entry } = record;
    const kindFields = kind === 'move' ? moveFields(getHerd().paddocks, entry) : treatmentFields(entry);
    const common = commonFields(entry);
    const { form } = buildForm([...kindFields.fields, ...common.fields], async () => {
        const failure = await saveEdit(groupId, { title: kindFields.title() }, { ...common.entry(), ...kindFields.entry() });
        if (!failure) onSaved();
        return failure;
    });
    return { form, refresh: () => { } };
}

export function animalForm({ record, getHerd, displayName, onSaved }) {
    const entry = record?.entry;
    const { animals, breeds, paddocks, statuses } = getHerd();
    const known = animals.filter(animal => typeof animal.id === 'number');
    const parents = classes => [[NONE, 'Unknown'], ...known
        .filter(animal => classes.includes(animal.class))
        .map(animal => [animal.id, displayName(animal)])];
    const onFarmFirst = [...statuses].sort((a, b) => Number(b.onFarm) - Number(a.onFarm));

    const tag = input('tag', { maxlength: 50, required: '', autocomplete: 'off', autocapitalize: 'characters', spellcheck: 'false' });
    const name = input('name', { maxlength: 100, autocomplete: 'off' });
    const animalClass = select('class', CLASSES.map(value => [value, value]));
    const calfType = select('calfType', [[NONE, 'Not recorded'], ...CALF_TYPES.map(value => [value, `${value} calf`])]);
    const pregnant = input('isPregnant', { type: 'checkbox' });
    const breed = select('breed', [[NONE, 'Not recorded'], ...itemOptions(breeds)]);
    const birthDate = input('birthDate', { type: 'date', max: entry?.date ?? localToday() });
    const origin = select('origin', [['', 'Choose…'], ...Object.entries(ORIGINS)]);
    const purchaseDate = input('purchaseDate', { type: 'date', max: entry?.date ?? localToday() });
    const status = select('status', onFarmFirst.map(item => [item.id, item.onFarm ? item.name : `${item.name} (off farm)`]));
    const dam = select('dam', parents(['Cow', 'Heifer']));
    const sire = select('sire', parents(['Bull']));
    const paddock = select('paddock', [[NONE, 'None'], ...itemOptions(paddocks)]);
    const notes = input('notes', { rows: 2 });
    needsText(tag, 'Type the tag number.');

    if (entry) {
        tag.value = entry.tag;
        name.value = entry.name ?? '';
        choose(animalClass, entry.class);
        choose(calfType, entry.calfType ?? NONE);
        pregnant.checked = entry.isPregnant;
        choose(breed, entry.breedId ?? NONE);
        birthDate.value = entry.birthDate ?? '';
        choose(origin, entry.origin ?? '');
        purchaseDate.value = entry.purchaseDate ?? '';
        choose(status, entry.statusId);
        choose(dam, entry.damId ?? NONE);
        choose(sire, entry.sireId ?? NONE);
        choose(paddock, entry.paddockId ?? NONE);
        notes.value = entry.notes ?? '';
    }

    const calfTypeField = field('Calf type', calfType);
    const pregnantField = field('Pregnant', pregnant);
    pregnantField.classList.add('tick');
    const purchaseDateField = field('Purchase date (optional)', purchaseDate);
    const paddockField = field('Starting paddock', paddock);

    const isCalf = () => animalClass.value === 'Calf';
    const canBePregnant = () => animalClass.value === 'Cow' || animalClass.value === 'Heifer';
    const isPurchased = () => origin.value === 'Purchased';
    const isOnFarm = () => statuses.find(item => item.id === Number(status.value))?.onFarm ?? true;

    function showFields() {
        calfTypeField.hidden = !isCalf();
        pregnantField.hidden = !canBePregnant();
        purchaseDateField.hidden = purchaseDate.disabled = !isPurchased();
        paddockField.hidden = !isOnFarm();
        paddock.required = isOnFarm();
    }

    const { form } = buildForm([
        field('Tag number', tag), field('Name (optional)', name), field('Class', animalClass), calfTypeField, pregnantField,
        field('Breed', breed), field('Birth date', birthDate), field('Origin', origin), purchaseDateField, field('Status', status), field('Dam', dam), field('Sire', sire),
        paddockField, field('Notes', notes),
    ], async () => {
        const details = {
            tag: tag.value.trim(),
            name: textOf(name),
            class: animalClass.value,
            calfType: isCalf() && calfType.value !== NONE ? calfType.value : null,
            isPregnant: canBePregnant() && pregnant.checked,
            breedId: optionalId(breed),
            birthDate: birthDate.value || null,
            origin: origin.value,
            purchaseDate: isPurchased() ? purchaseDate.value || null : null,
            statusId: Number(status.value),
            paddockId: isOnFarm() ? optionalId(paddock) : null,
            damId: optionalId(dam),
            sireId: optionalId(sire),
            notes: textOf(notes),
        };
        if (details.purchaseDate && details.birthDate && details.purchaseDate < details.birthDate) {
            return 'Purchase date can’t be before the birth date.';
        }
        const taken = getHerd().animals.some(animal =>
            animal.tag === details.tag && !(entry && animal.offlineId === entry.offlineId));
        if (taken) return `Tag ${details.tag} is already in use.`;

        const about = displayName(details);
        if (record) {
            const failure = await saveEdit(record.groupId, { about, animalName: about }, details);
            if (!failure) onSaved();
            return failure;
        }
        await addRecords('animal', 'New animal', about, [{ animalName: about, date: localToday(), ...details }]);
        onSaved();
    });
    form.addEventListener('change', showFields);
    showFields();
    return { form, refresh: () => { } };
}
