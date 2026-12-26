'use strict';

// 分界线脱离原生滑块绘制，保留触摸、键盘和读屏操作。
const range = document.querySelector('#split');
function compare() {
  range.parentElement.style.setProperty('--split', range.value + '%');
  range.setAttribute('aria-valuetext', '初版占 ' + range.value + '%，新版占 ' + (100 - range.valueAsNumber) + '%');
}
range.addEventListener('input', compare);
for (const button of document.querySelectorAll('[data-split]')) {
  button.addEventListener('click', () => {
    range.value = button.dataset.split;
    compare();
  });
}
compare();

const thumbs = Array.from(document.querySelectorAll('.thumbs button'));
const image = document.querySelector('#plate img');
let current = 0;
function show(index) {
  thumbs[current].setAttribute('aria-pressed', 'false');
  current = (index + thumbs.length) % thumbs.length;
  const thumb = thumbs[current];
  thumb.setAttribute('aria-pressed', 'true');
  const [number, title] = thumb.getAttribute('aria-label').split(' ');
  image.alt = thumb.dataset.alt;
  image.src = thumb.querySelector('img').src;
  image.parentElement.href = image.src;
  document.querySelector('.counter span').textContent = number;
  document.querySelector('.notes h3').textContent = title;
  document.querySelector('.notes .copy').textContent = thumb.dataset.copy;
}
thumbs.forEach((button, index) => button.addEventListener('click', () => show(index)));
document.querySelector('#previous').addEventListener('click', () => show(current - 1));
document.querySelector('#next').addEventListener('click', () => show(current + 1));

// 通过文字稿生成同一份 WebVTT，双击本地 HTML 也能显示字幕。
const video = document.querySelector('#recording');
const cues = Array.from(document.querySelectorAll('#transcript li'), item =>
  item.dataset.start + ' --> ' + item.dataset.end + ' line:14%\n' + item.querySelector('span').textContent
);
const track = document.querySelector('#subtitles');
track.src = URL.createObjectURL(new Blob(['WEBVTT\n\n' + cues.join('\n\n') + '\n'], {type:'text/vtt'}));

const chapters = Array.from(document.querySelectorAll('.chapters button'));
const note = document.querySelector('#player-note');
let chapter = chapters[0];
function markChapter() {
  let next = chapters[0];
  for (const button of chapters) {
    if (Number(button.dataset.at) > video.currentTime) break;
    next = button;
  }
  if (chapter === next) return;
  chapter.removeAttribute('aria-current');
  next.setAttribute('aria-current', 'true');
  chapter = next;
}
for (const button of chapters) {
  button.addEventListener('click', async () => {
    video.scrollIntoView({block:'nearest'});
    video.currentTime = Number(button.dataset.at);
    try {
      await video.play();
      note.textContent = '';
    } catch (error) {
      if (error.name !== 'AbortError' && !video.error) note.textContent = '已定位章节，请点播放器中的播放键继续。';
    }
  });
}
video.addEventListener('timeupdate', markChapter);
video.addEventListener('seeked', markChapter);
video.addEventListener('error', () => {
  note.textContent = '没有读取到本地录屏。请保留工程内的 Builds/Media 目录，或展开下方文字稿。';
});
