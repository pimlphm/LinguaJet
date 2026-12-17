from reportlab.pdfgen import canvas
from reportlab.lib.colors import HexColor
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.cidfonts import UnicodeCIDFont
from PIL import Image,ImageDraw,ImageFont
from pathlib import Path
root=Path(__file__).resolve().parents[1] / '.local' / 'pdfwork'
root.mkdir(parents=True,exist_ok=True)
pdfmetrics.registerFont(UnicodeCIDFont('STSong-Light'))
pdf=canvas.Canvas(str(root/'fixture.pdf'),pagesize=(600,780),pageCompression=1)
def box(x,y,w,h,c):
    pdf.setFillColor(HexColor(c));pdf.rect(x,780-y-h,w,h,stroke=0,fill=1)
def row(x,y,s,pt=12,fg='#152948',f='STSong-Light'):
    pdf.setFont(f,pt);pdf.setFillColor(HexColor(fg));pdf.drawString(x,780-y,s)
box(0,0,600,180,'#163044')
box(40,42,50,4,'#31caa4')
row(40,84,'城市图书馆',28,'#FFFFFF')
row(40,119,'明天上午开放',17,'#47dcca')
row(40,150,'请提前准备好借书证。',12,'#FFFFFF')
row(425,46,'2026    /    12',12,'#FFFFFF','Helvetica-Bold')
row(40,236,'参观须知',19,'#15595d');row(318,236,'本周活动',19,'#15595d')
row(40,270,'请在服务台登记。');row(318,270,'周六上午举办读书会。')
row(40,292,'阅览室内请保持安静。');row(318,292,'欢迎学生和家长参加。')
box(40,332,520,39,'#17595c')
for x,s in [(51,'楼层'),(183,'开放区域'),(417,'开放时间')]:row(x,357,s,13,'#FFFFFF')
for i,(a,b,d) in enumerate([('一楼','儿童阅览室','09:00 - 17:00'),('二楼','自习室','09:00 - 20:00'),('三楼','科技期刊','10:00 - 16:00')]):
    box(40,371+i*37,520,37,['#ecf5f7','#f7f8fa'][i%2]);row(51,395+i*37,a);row(183,395+i*37,b);row(417,395+i*37,d,11,'#152948','Helvetica')
for x in [40,172,406,560]:box(x,332,0.8,150,'#9ab7be')
row(40,547,'阅读报告',18,'#15595d')
row(40,579,'本月读者人数上升了 12%。')
im=Image.new('RGB',(450,260),'#EDF7F5');d=ImageDraw.Draw(im)
for i,h in enumerate((102,164,145,177,192)): d.rounded_rectangle((50+74*i,225-h,96+74*i,225),radius=5,fill=['#41beac','#15595d'][i%2])
im.save(root/'bars.png')
pdf.drawImage(str(root/'bars.png'),326,780-526-130,width=225,height=130)
box(40,711,520,1,'#c5d8da');row(40,739,'访问网站',11,'#007868');row(515,739,'1   /   2',10,'#152948','Helvetica')
pdf.linkURL('https://example.org/',(39,34,104,54),relative=0,thickness=0)
pdf.showPage()
row(40,73,'阅读计划',26,'#163044')
row(40,120,'图书馆每周开放六天，周一全天闭馆。',15)
row(40,168,'欢迎读者提出建议。',15)
row(40,200,'https://example.org/',12,'#15595d','Helvetica')
row(515,739,'2   /   2',10,'#152948','Helvetica')
pdf.showPage();pdf.save()
im=Image.new('RGB',(1250,1650),'white');d=ImageDraw.Draw(im);f=ImageFont.truetype('arial.ttf',size=47)
for i,s in enumerate(['Library visitor guide','The library will open tomorrow morning.','Please bring your library card.', 'Reading rooms are on the second floor.']): d.text((90,150+120*i),s,font=f,fill='#122531')
im.save(root/'scan.pdf','PDF',resolution=150.0)
many=canvas.Canvas(str(root/'long.pdf'),pagesize=(600,780),pageCompression=1)
for i in range(1,51):
    many.setFont('STSong-Light',16)
    many.drawString(35,703,'第'+str(i)+'次实验结果表明，材料的导热系数随温度升高而增加。')
    many.drawString(35,658,'研究人员将于明天上午重新测量温度。')
    many.showPage()
many.save()
