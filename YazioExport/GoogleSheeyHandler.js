const SECRET_KEY = "tS2kkgVGl7ZIfhmMrxcsQvVRJ4mgrYA2r55qzHsH";
const HEADERS = ["Дата", "Приём пищи", "Название", "Граммы", "Ккал", "Белки", "Жиры", "Углеводы"];

function doPost(e) {
  try {
    if (!e.parameter || e.parameter.key !== SECRET_KEY) {
      return ContentService.createTextOutput(JSON.stringify({ status: "unauthorized" }))
        .setMimeType(ContentService.MimeType.JSON);
    }

    const rawBody = e.postData ? e.postData.contents : "";
    const rows = JSON.parse(rawBody);

    if (!Array.isArray(rows) || rows.length === 0) {
      return ContentService.createTextOutput(JSON.stringify({ status: "empty" }))
        .setMimeType(ContentService.MimeType.JSON);
    }

    // 1. Группируем входящие записи по месяцу ("YYYY-MM")
    const groupedByMonth = {};
    for (const r of rows) {
      const dateStr = String(r.date ?? "").trim();
      if (dateStr.length < 7) continue;

      const monthKey = dateStr.substring(0, 7);
      if (!groupedByMonth[monthKey]) {
        groupedByMonth[monthKey] = [];
      }
      groupedByMonth[monthKey].push(r);
    }

    const ss = SpreadsheetApp.getActiveSpreadsheet();
    const summary = {};
    let hasNewSheets = false;

    // 2. Обрабатываем каждый месяц и записываем в одноимённый лист
    for (const [monthName, monthRows] of Object.entries(groupedByMonth)) {
      let sheet = ss.getSheetByName(monthName);
      if (!sheet) {
        // Вставляем новый лист сразу в самое начало (позиция 0)
        sheet = ss.insertSheet(monthName, 0);
        sheet.appendRow(HEADERS);
        sheet.getRange(1, 1, 1, HEADERS.length).setFontWeight("bold");
        sheet.setFrozenRows(1);
        hasNewSheets = true;
      }

      upsertMonthRows(sheet, monthRows);
      summary[monthName] = monthRows.length;
    }

    // 3. Если создавались новые листы, выстраиваем все месячные листы от нового к старому
    if (hasNewSheets) {
      sortMonthSheetsDesc(ss);
    }

    SpreadsheetApp.flush();

    return ContentService.createTextOutput(JSON.stringify({
      status: "ok",
      sheetsUpdated: summary
    })).setMimeType(ContentService.MimeType.JSON);

  } catch (err) {
    return ContentService.createTextOutput(JSON.stringify({
      status: "error",
      message: err.toString()
    })).setMimeType(ContentService.MimeType.JSON);
  }
}

function upsertMonthRows(sheet, monthRows) {
  const lastCol = HEADERS.length;
  const targetDates = new Set(
    monthRows.map(r => String(r.date ?? "").trim())
  );

  // Читаем текущие строки этого месячного листа и отфильтровываем обновляемые даты
  const lastRow = sheet.getLastRow();
  let keptRows = [];

  if (lastRow > 1) {
    const existingValues = sheet.getRange(2, 1, lastRow - 1, lastCol).getValues();
    const existingDates = sheet.getRange(2, 1, lastRow - 1, 1).getDisplayValues();

    for (let i = 0; i < existingValues.length; i++) {
      const cellDate = existingDates[i][0].trim();
      if (!targetDates.has(cellDate)) {
        existingValues[i][0] = "'" + cellDate;
        keptRows.push(existingValues[i]);
      }
    }
  }

  // Формируем новые строки строго из camelCase полей
  const newValues = monthRows.map(r => [
    "'" + String(r.date ?? "").trim(),
    r.meal ?? "",
    r.name ?? "",
    r.grams ?? 0,
    r.kcal ?? 0,
    r.protein ?? 0,
    r.fat ?? 0,
    r.carbs ?? 0
  ]);

  // Объединяем и сортируем по дате (1-й столбец)
  const finalRows = keptRows.concat(newValues).sort((a, b) => {
    const dateA = String(a[0]).replace(/^'/, "");
    const dateB = String(b[0]).replace(/^'/, "");
    return dateA.localeCompare(dateB);
  });

  if (lastRow > 1) {
    sheet.getRange(2, 1, lastRow - 1, lastCol).clearContent();
  }

  if (finalRows.length > 0) {
    sheet.getRange(2, 1, finalRows.length, lastCol).setValues(finalRows);
  }
}

function sortMonthSheetsDesc(ss) {
  const monthPattern = /^\d{4}-\d{2}$/;
  const monthSheets = ss.getSheets()
    .filter(s => monthPattern.test(s.getName()))
    .sort((a, b) => b.getName().localeCompare(a.getName())); // убывание: "2026-12" -> "2026-11"

  for (let i = 0; i < monthSheets.length; i++) {
    ss.setActiveSheet(monthSheets[i]);
    ss.moveActiveSheet(i + 1); // в moveActiveSheet нумерация позиций начинается с 1
  }
}
