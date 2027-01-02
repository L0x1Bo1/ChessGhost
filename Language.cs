using System;
using System.IO;
using System.Collections.Generic;

namespace ChessGhost {
internal static class Language {
    static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChessGhost","language.txt");
    static bool russian=Load(Settings);
    internal static bool Load(string path){
        try {if(File.Exists(path))using(var file=File.OpenText(path))return file.ReadLine()=="ru";}
        catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }
    public static bool Toggle(){
        russian=!russian;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(Settings));
            File.WriteAllText(Settings,russian?"ru":"en");
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }

    static readonly Dictionary<string,string> captions=new Dictionary<string,string>(StringComparer.Ordinal){
        {"Language · RU","Language · EN"},
        {"Выбрано","Selected"},
        {"Не выбрано","Not selected"},
        {"Авто включено","Auto on"},
        {"Авто выключено","Auto off"},
        {"Авто","Auto"},
        {"Выделить доску","Select board"},
        {"Найти ход","Find move"},
        {"Снизу белые","White at bottom"},
        {"Снизу чёрные","Black at bottom"},
        {"Ход · авто","Turn · Auto"},
        {"Выдели доску для анализа","Select a board to analyze"},
        {"В режиме «Авто» твои фигуры снизу.","In Auto mode, your pieces go at the bottom."},
        {"Сила игры","Playing strength"},
        {"Настройка действует до закрытия.","Strength set for this session only."},
        {"Язык изменён до закрытия.","Language set for this session only."},
        {"Темп","Time control"},
        {"Темп действует до закрытия.","Time control set for this session only."},
        {"Позиция FEN","FEN position"},
        {"FEN или ряд a–h","FEN or back rank a–h"},
        {"Пример","Example"},
        {"Сброс темы","Reset theme"},
        {"Выдели новую доску в стартовой позиции.","Select the new board in its starting position."},
        {"Калибровка сброшена.","Calibration reset."},
        {"Разобрать","Analyze"},
        {"Открой chess.com/analysis","Open chess.com/analysis"},
        {"Открой lichess.org/analysis","Open lichess.org/analysis"},
        {"Убрать стрелку","Hide arrow"},
        {"Enter   ·   Найти ход","Enter   ·   Find move"},
        {"Автоматический разбор выключен.","Auto analysis off."},
        {"Выдели доску от 240 пикселей.","Select a board at least 240 px wide."},
        {"Слежу за доской…","Watching the board…"},
        {"Пауза · открой доску целиком.","Paused · Show the entire board."},
        {"Проверяю позицию…","Checking position…"},
        {"Жду ход соперника…","Waiting for your opponent…"},
        {"Проверь выделение доски.","Check the board selection."},
        {"Очередь хода не определена.","Could not determine whose turn it is."},
        {"Перечитываю доску…","Reading the board again…"},
        {"Жду, пока доска освободится…","Waiting for the board to clear…"},
        {"Доска считана. Можно искать ход.","Board read. Ready to find a move."},
        {"Проверь рамку, ориентацию и очередь хода.","Check the selection, orientation and turn."},
        {"Не удалось захватить доску.","Could not capture the board."},
        {"Снимок отклонён. Проверь рамку и фигуры.","Invalid capture. Check the selection and pieces."},
        {"Проверь FEN и сторону хода.","Check the FEN and side to move."},
        {"Ищу ход…","Finding a move…"},
        {"Нет допустимых ходов. Мат или пат.","No legal moves. Checkmate or stalemate."},
        {"Баланс / Сильно · 1–2 из 5 слабее","Balanced / Strong · Weaker in 1–2 of 5 games"},
        {"Лучший ход ≥ 85% · допуск 0,18 пешки","Best move ≥ 85% · Tolerance 0.18 pawns"},
        {"Лучший ход ≥ 95% · допуск 0,08 пешки","Best move ≥ 95% · Tolerance 0.08 pawns"},
        {"Всегда первый выбор Stockfish","Always Stockfish’s top choice"},
        {"Выдели доску от угла до угла     ·     Esc для отмены","Select the board from corner to corner     ·     Esc to cancel"},
        {"Сначала выдели доску в начале партии.","Select the board at the start of a game first."},
        {"Новая тема? Выдели доску в начале партии.","New theme? Select the board at game start."},
        {"Выдели всю доску размером от 240 пикселей.","Select the whole board, at least 240 px wide."},
        {"Не различаю цвета. Проверь рамку доски.","Colors unclear. Check the board selection."},
        {"Проверь рамку или введи в FEN первый ряд (a–h).","Check edges or enter back rank (a–h) in FEN."},
        {"Фигуры неразличимы. Увеличь доску.","Pieces unclear. Enlarge the board."},
        {"Выбери, чей ход, и повтори разбор.","Choose whose turn it is and try again."},
        {"Проверь доску и очередь хода.","Check the board and side to move."},
        {"Неверная позиция FEN","Invalid FEN position"},
        {"Stockfish не ответил","Stockfish did not respond"},
    };

    // Only composed captions need substitution. Match whole phrases before shorter terms.
    static readonly string[,] parts={
        {"Режим «","Mode · "},
        {"Темп «","Speed · "},
        {"Легко","Easy"},
        {"Баланс","Balanced"},
        {"Сильно","Strong"},
        {"Макс.","Max"},
        {"Микс","Mix"},
        {"Пуля","Bullet"},
        {"Блиц","Blitz"},
        {"Рапид","Rapid"},
        {" мс на поиск хода"," ms per move"},
        {"Доска   ","Board   "},
        {"Ход белых","White to move"},
        {"Ход чёрных","Black to move"},
        {" · нет полной истории для рокировки и взятия на проходе"," · Castling and en passant history incomplete"},
        {"Проверь ","Check "},
        {" и убери подсказки с доски."," and hide board hints."},
        {"Движок не ответил.","Engine did not respond."},
        {"Ошибка Stockfish.","Stockfish error."},
        {" Нажми «Найти ход»."," Click Find move."},
        {" Повторяю…"," Retrying…"},
        {" Повтор через 30 с."," Retrying in 30 s."},
        {"Сильные ","Strong "},
        {"Неточности ","Inaccuracies "},
        {"Ошибки ","Mistakes "},
        {"Зевки ","Blunders "},
        {"Лучший ход","Best move"},
        {"Хороший ход","Good move"},
        {"Неточность","Inaccuracy"},
        {"Ошибка","Mistake"},
        {"Зевок","Blunder"},
        {"   ·   10 с","   ·   10 s"},
        {"»",""},
    };
    public static string Text(string source){
        if(russian || string.IsNullOrEmpty(source))return source;
        string translated;
        if(captions.TryGetValue(source,out translated))return translated;
        for(int i=0;i<parts.GetLength(0);i++){
            string key=parts[i,0];
            if(source.Contains(key))source=source.Replace(key,parts[i,1]);
        }
        return source;
    }
}
}
